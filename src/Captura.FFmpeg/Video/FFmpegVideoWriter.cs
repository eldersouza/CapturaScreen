using System;
using System.Diagnostics;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Captura.Video;

namespace Captura.FFmpeg
{
    /// <summary>
    /// Encode Video using FFmpeg.exe
    /// </summary>
    class FFmpegWriter : IVideoFileWriter
    {
        readonly NamedPipeServerStream _audioPipe;

        readonly Process _ffmpegProcess;
        readonly NamedPipeServerStream _ffmpegIn;
        byte[] _videoBuffer;
        byte[] _lastVideoFrame;

        // Semaphore limits pending frames to prevent pipe saturation.
        // Increased to 2000 from 1000 to minimize visual artifacts.
        // Each frame can occupy the semaphore for an indeterminate amount of time while FFmpeg processes it.
        // readonly SemaphoreSlim _spVideo = new SemaphoreSlim(2000);
        readonly SemaphoreSlim _spVideo = new SemaphoreSlim(8);

        // Timeout for acquiring the semaphore. If exceeded, frame is dropped
        // (backpressure mode). Increased from 50ms to 75ms to reduce unnecessary drops
        // while maintaining fast reaction to real saturation.
        readonly TimeSpan _spTimeout = TimeSpan.FromMilliseconds(75);

        // If too many frames are dropped in a row, FFmpeg might be stuck and
        // further recording will just fill buffers. Stop early with a clear error.
        const int MaxExcessiveDrops = 10000;
        int _excessiveDropStreak;

        static string GetPipeName() => $"captura-{Guid.NewGuid()}";

        /// <summary>
        /// Creates a new instance of <see cref="FFmpegWriter"/>.
        /// </summary>
        public FFmpegWriter(FFmpegVideoWriterArgs Args)
        {
            if (!FFmpegService.FFmpegExists)
            {
                throw new FFmpegNotFoundException();
            }

            var nv12 = Args.ImageProvider.DummyFrame is INV12Frame;

            var settings = ServiceProvider.Get<FFmpegSettings>();

            var w = Args.ImageProvider.Width;
            var h = Args.ImageProvider.Height;

            // IF nv12 ("Use GDI instead of DesktopDuplication" unchecked):
            // Use GPU Shader Direct3D 11 to convert BGRA (Desktop Duplication) to NV12, and:
            // allocate w*h*1.5 bytes
            _videoBuffer = new byte[(int)(w * h * (nv12 ? 1.5 : 4))];

            var videoPipeName = GetPipeName();

            var argsBuilder = new FFmpegArgsBuilder();

            // NOTE: -thread_queue_size is only valid as an input option in older
            // FFmpeg builds. In newer builds (e.g. FFmpeg 9.x) it became a muxer
            // option and causes "Error parsing options for input file", aborting
            // before any recording starts.
            argsBuilder.AddInputPipe(videoPipeName)
                .AddArg("framerate", Args.FrameRate)
                .SetFormat("rawvideo")
                .AddArg("pix_fmt", nv12 ? "nv12" : "rgb32")
                // .AddArg("pix_fmt", "rgb32")
                // .AddArg("pix_fmt", "bgra")
                .SetVideoSize(w, h);

            var output = argsBuilder.AddOutputFile(Args.FileName)
                .SetFrameRate(Args.FrameRate);

            Args.VideoCodec.Apply(settings, Args, output);

            if (settings.Resize)
            {
                var width = settings.ResizeWidth;
                var height = settings.ResizeHeight;

                if (width % 2 == 1)
                    ++width;

                if (height % 2 == 1)
                    ++height;

                // output.AddArg("vf", $"scale={width}:{height}");
                output.ApplyResize(width, height);
            }

            if (Args.AudioProvider != null)
            {
                var audioPipeName = GetPipeName();

                argsBuilder.AddInputPipe(audioPipeName)
                    .SetFormat("s16le")
                    .SetAudioCodec("pcm_s16le")
                    .SetAudioFrequency(Args.Frequency)
                    .SetAudioChannels(Args.Channels);

                Args.VideoCodec.AudioArgsProvider(Args.AudioQuality, output);

                var wf = Args.AudioProvider.WaveFormat;

                _audioBytesPerFrame = (int)((1.0 / Args.FrameRate)
                                            * wf.SampleRate
                                            * wf.Channels
                                            * (wf.BitsPerSample / 8.0));

                // UpdatePeriod * Frequency * (Bytes per Sample) * Channels * 2
                var calculatedAudioBuffer = (int)((1000.0 / Args.FrameRate) * 44.1 * 2 * 2 * 2);

                // Ensures a minimum buffer of 1 MB (~5.8 seconds of 44.1kHz stereo PCM audio)
                // to prevent deadlock while codecs with lookahead (e.g., x264) fill the initial queue.
                var audioBufferSize = Math.Max(calculatedAudioBuffer, 1024 * 1024);

                _audioPipe = new NamedPipeServerStream(audioPipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, audioBufferSize);
            }

            _ffmpegIn = new NamedPipeServerStream(videoPipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, _videoBuffer.Length);

            _ffmpegProcess = FFmpegService.StartFFmpeg(argsBuilder.GetArgs(), Args.FileName, out _);
        }

        /// <summary>
        /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
        /// </summary>
        public void Dispose()
        {
            _lastFrameTask?.Wait();
            _lastAudio?.Wait();

            _ffmpegIn.Dispose();

            _audioPipe?.Dispose();

            _ffmpegProcess.WaitForExit();

            _videoBuffer = null;
            _lastVideoFrame = null;
        }

        /// <summary>
        /// Gets whether audio is supported.
        /// </summary>
        public bool SupportsAudio { get; } = true;

        bool _firstAudio = true;

        Task _lastAudio;

        /// <summary>
        /// Write audio block to Audio Stream.
        /// </summary>
        /// <param name="Buffer">Buffer containing audio data.</param>
        /// <param name="Length">Length of audio data in bytes.</param>
        public void WriteAudio(byte[] Buffer, int Offset, int Length)
        {
            // Might happen when writing Gif
            if (_audioPipe == null)
                return;

            if (_ffmpegProcess.HasExited)
            {
                throw new FFmpegException(_ffmpegProcess.ExitCode);
            }

            if (_firstAudio)
            {
                if (!_audioPipe.WaitForConnection(5000))
                {
                    throw new Exception("Cannot connect Audio pipe to FFmpeg");
                }

                _firstAudio = false;
            }

            // We don't need semaphores for audio since audio frames arrive less often.
            _lastAudio?.Wait();

            // Drop audio bytes to sync with video once we've reached stability from frame side.
            if (_initialStability)
            {
                var audioBytesToDrop = _skippedFrames * _audioBytesPerFrame - _audioBytesDropped;

                // Drop whole buffer
                if (audioBytesToDrop >= Length)
                {
                    _audioBytesDropped += Length;
                    return;
                }

                // Drop part of buffer
                if (audioBytesToDrop > 0)
                {
                    Offset += audioBytesToDrop;
                    Length -= audioBytesToDrop;
                    _audioBytesDropped += audioBytesToDrop;
                }
            }

            _lastAudio = _audioPipe.WriteAsync(Buffer, Offset, Length);
        }

        bool _firstFrame = true;

        bool _initialStability;
        int _frameStreak;
        const int FrameStreakThreshold = 50;
        int _skippedFrames;
        readonly int _audioBytesPerFrame;
        int _audioBytesDropped;

        Task _lastFrameTask;

        /// <summary>
        /// Writes an Image frame.
        /// </summary>
        public void WriteFrame(IBitmapFrame Frame)
        {
            if (_ffmpegProcess.HasExited)
            {
                Frame.Dispose();
                throw new FFmpegException(_ffmpegProcess.ExitCode);
            }

            if (_firstFrame)
            {
                if (!_ffmpegIn.WaitForConnection(5000))
                {
                    throw new Exception("Cannot connect Video pipe to FFmpeg");
                }

                _firstFrame = false;
            }

            if (_lastFrameTask == null)
            {
                _lastFrameTask = Task.CompletedTask;
            }

            // Wait for the previous write operation on the pipe to complete before overwriting _videoBuffer,
            // preventing corruption of the frame in transit and an infinite accumulation of Tasks.
            if (!_lastFrameTask.IsCompleted)
            {
                if (!_lastFrameTask.Wait(_spTimeout))
                {
                    if (!(Frame is RepeatFrame))
                    {
                        Frame.Dispose();
                    }

                    ++_skippedFrames;
                    ++_excessiveDropStreak;

                    if (_excessiveDropStreak < MaxExcessiveDrops / 2)
                    {
                        ++_frameStreak;
                    }

                    if (_excessiveDropStreak >= MaxExcessiveDrops)
                    {
                        string errorMsg = $"FFmpeg appears frozen (too many drops: {_excessiveDropStreak}). Last encoding output check: [no output]";
                        _ffmpegProcess?.Kill();
                        throw new FFmpegException(-1, new TimeoutException(errorMsg));
                    }

                    return;
                }
            }

            if (!(Frame is RepeatFrame))
            {
                using (Frame)
                {
                    if (Frame.Unwrap() is INV12Frame nv12Frame)
                    {
                        nv12Frame.CopyNV12To(_videoBuffer);
                    }
                    else Frame.CopyTo(_videoBuffer);
                }

                // Reuse the previous-frame buffer. Allocating a full frame for every
                // frame puts large objects on the LOH and can exhaust memory during
                // long or high-resolution recordings.
                _lastVideoFrame ??= new byte[_videoBuffer.Length];
                Buffer.BlockCopy(_videoBuffer, 0, _lastVideoFrame, 0, _videoBuffer.Length);
            }
            else if (_lastVideoFrame == null)
            {
                return;
            }
            else
            {
                Buffer.BlockCopy(_lastVideoFrame, 0, _videoBuffer, 0, _videoBuffer.Length);
            }

            // Drop frames if semaphore cannot be acquired soon enough.
            // Frames are dropped mostly in the beginning of recording till at least one audio frame is received.
            if (!_spVideo.Wait(_spTimeout))
            {
                ++_skippedFrames;
                ++_excessiveDropStreak;

                // Reset streak if we successfully write after a dip
                if (_excessiveDropStreak < MaxExcessiveDrops / 2)
                {
                    ++_frameStreak;
                }

                // If too many drops in a row, FFmpeg might be frozen. Stop early.
                if (_excessiveDropStreak >= MaxExcessiveDrops)
                {
                    string errorMsg = $"FFmpeg appears frozen (too many drops: {_excessiveDropStreak}). Last encoding output check: [no output]";
                    _ffmpegProcess?.Kill();
                    throw new FFmpegException(-1, new TimeoutException(errorMsg));
                }

                return;
            }

            // Reset streak on successful acquisition
            _excessiveDropStreak = 0;

            // Most of the drops happen in beginning of video, once that stops, sync can be done.
            if (!_initialStability)
            {
                ++_frameStreak;
                if (_frameStreak > FrameStreakThreshold)
                {
                    _initialStability = true;
                }
            }

            try
            {
                // Check if last write failed.
                if (_lastFrameTask != null && _lastFrameTask.IsFaulted)
                {
                    _lastFrameTask.Wait();
                }

                _lastFrameTask = _lastFrameTask.ContinueWith(async M =>
                {
                    try
                    {
                        await _ffmpegIn.WriteAsync(_videoBuffer, 0, _videoBuffer.Length);
                    }
                    finally
                    {
                        _spVideo.Release();
                    }
                }).Unwrap();
            }
            catch (Exception e) when (_ffmpegProcess.HasExited)
            {
                throw new FFmpegException(_ffmpegProcess.ExitCode, e);
            }
        }
    }
}
