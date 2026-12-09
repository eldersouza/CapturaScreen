using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Captura.FFmpeg;
using Captura.SharpAvi;
using Captura.Video;

namespace Captura.ViewModels
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class VideoWritersViewModel : NotifyPropertyChanged
    {
        public class VideoContainerOption
        {
            public VideoContainerOption(string Name, string Extension)
            {
                this.Name = Name;
                this.Extension = Extension;
            }

            public string Name { get; }

            public string Extension { get; }

            public override string ToString() => Name;
        }

        public IReadOnlyList<IVideoWriterProvider> VideoWriterProviders { get; }
        readonly ObservableCollection<IVideoWriterItem> _videoWriters = new ObservableCollection<IVideoWriterItem>();
        public ReadOnlyObservableCollection<IVideoWriterItem> AvailableVideoWriters { get; }

        public IReadOnlyList<VideoContainerOption> AvailableContainers { get; } = new[]
        {
            new VideoContainerOption("AVI", ".avi"),
            new VideoContainerOption("MP4", ".mp4"),
            new VideoContainerOption("MKV", ".mkv")
        };

        public IEnumerable<IVideoConverter> AvailablePostWriters { get; }

        readonly GpuEncoderDetector _gpuEncoderDetector = new GpuEncoderDetector();

        GpuAvailableCache _gpuCache;

        public VideoWritersViewModel(IEnumerable<IVideoWriterProvider> WriterProviders,
            IEnumerable<IVideoConverter> PostWriters,
            SharpAviWriterProvider SharpAviWriterProvider)
        {
            VideoWriterProviders = WriterProviders.ToList();

            AvailableVideoWriters = new ReadOnlyObservableCollection<IVideoWriterItem>(_videoWriters);

            AvailablePostWriters = PostWriters;
            SelectedPostWriter = PostWriters.FirstOrDefault();

            AvailableStepWriters = new IVideoWriterItem[]
            {
                new StepsVideoWriterItem(SharpAviWriterProvider.First()),
                new ImageFolderWriterItem()
            };

            SelectedStepsWriter = AvailableStepWriters[0];

            if (VideoWriterProviders.Count > 0)
                SelectedVideoWriterKind = VideoWriterProviders[0];

            SelectedVideoContainer = AvailableContainers.FirstOrDefault();

            // Kick off GPU detection in the background; refresh availability when done.
            LoadGpuAvailabilityAsync();
        }

        async void LoadGpuAvailabilityAsync()
        {
            try
            {
                _gpuCache = await _gpuEncoderDetector.GetCacheAsync();

                RefreshCodecs();
            }
            catch
            {
                // Detection failure must not break codec listing; everything stays selectable.
            }
        }

        bool IsCodecAvailable(IVideoWriterItem item)
        {
            if (item == null)
                return false;

            // Non-FFmpeg items and CPU codecs are always available.
            if (!(item is IHardwareCodec hardwareCodec))
                return true;

            if (hardwareCodec.HardwareType == EncoderHardwareType.Cpu)
                return true;

            // No detection data yet: keep selectable to avoid flashing unavailable during startup.
            if (_gpuCache == null)
                return true;

            return _gpuCache.IsEncoderAvailable(hardwareCodec.FFmpegEncoderName)
                   || _gpuCache.IsHardwareAvailable(hardwareCodec.HardwareType);
        }

        static string UnavailableReasonFor(IVideoWriterItem item)
        {
            if (item is IHardwareCodec hardwareCodec)
            {
                switch (hardwareCodec.HardwareType)
                {
                    case EncoderHardwareType.IntelQsv: return "Intel QuickSync hardware not detected";
                    case EncoderHardwareType.NvidiaNvenc: return "NVIDIA NVENC hardware not detected";
                    case EncoderHardwareType.AmdAmf: return "AMD AMF hardware not detected";
                    default: return "Required hardware not detected";
                }
            }

            return null;
        }

        public void RefreshCodecs()
        {
            var lastVideoCodecName = SelectedVideoWriter?.ToString();

            _videoWriters.Clear();

            if (SelectedVideoWriterKind == null)
            {
                SelectedVideoWriter = null;
                return;
            }

            var items = SelectedVideoWriterKind.ToList();

            if (SelectedVideoWriterKind is FFmpegWriterProvider)
            {
                if (SelectedVideoContainer != null)
                {
                    items = items
                        .Where(M => string.Equals(M.Extension, SelectedVideoContainer.Extension, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(M.ToString(), "Custom", StringComparison.OrdinalIgnoreCase)
                            || M.GetType().Name == "CustomFFmpegVideoCodec")
                        .ToList();
                }
            }

            foreach (var writerItem in items)
            {
                if (writerItem is IVideoWriterAvailability availability)
                {
                    availability.IsAvailable = IsCodecAvailable(writerItem);
                    availability.UnavailableReason = availability.IsAvailable ? null : UnavailableReasonFor(writerItem);
                }

                _videoWriters.Add(writerItem);
            }

            if (_videoWriters.Count == 0)
            {
                SelectedVideoWriter = null;
                return;
            }

            var matchingVideoCodec = AvailableVideoWriters.FirstOrDefault(M => M.ToString() == lastVideoCodecName);

            if (matchingVideoCodec != null)
            {
                SelectedVideoWriter = matchingVideoCodec;
                return;
            }

            SelectedVideoWriter = _videoWriters[0];
        }

        IVideoWriterProvider _writerKind;

        public IVideoWriterProvider SelectedVideoWriterKind
        {
            get => _writerKind;
            set
            {
                if (_writerKind == value)
                    return;

                if (value != null)
                    _writerKind = value;

                OnPropertyChanged();

                UpdateSelectedContainerFromCurrentWriter();
                RefreshCodecs();
            }
        }

        VideoContainerOption _selectedVideoContainer;

        public VideoContainerOption SelectedVideoContainer
        {
            get => _selectedVideoContainer;
            set
            {
                if (value == null)
                    return;

                if (_selectedVideoContainer == value)
                    return;

                _selectedVideoContainer = value;
                OnPropertyChanged();
                RefreshCodecs();
            }
        }

        void UpdateSelectedContainerFromCurrentWriter()
        {
            if (!(SelectedVideoWriterKind is FFmpegWriterProvider))
            {
                return;
            }

            var currentExtension = SelectedVideoWriter?.Extension;

            if (string.IsNullOrWhiteSpace(currentExtension))
            {
                var first = AvailableContainers.FirstOrDefault();
                _selectedVideoContainer = first;
                OnPropertyChanged(nameof(SelectedVideoContainer));
                return;
            }

            var matchingContainer = AvailableContainers.FirstOrDefault(M => string.Equals(M.Extension, currentExtension, StringComparison.OrdinalIgnoreCase));

            if (matchingContainer == null)
            {
                matchingContainer = AvailableContainers.FirstOrDefault(M => string.Equals(M.Extension, ".mp4", StringComparison.OrdinalIgnoreCase));
            }

            _selectedVideoContainer = matchingContainer ?? AvailableContainers.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedVideoContainer));
        }

        IVideoWriterItem _writer;

        public IVideoWriterItem SelectedVideoWriter
        {
            get => _writer;
            set => Set(ref _writer, value ?? AvailableVideoWriters.FirstOrDefault());
        }

        IVideoConverter _postWriter;

        public IVideoConverter SelectedPostWriter
        {
            get => _postWriter;
            set => Set(ref _postWriter, value ?? AvailablePostWriters.FirstOrDefault());
        }

        public IReadOnlyList<IVideoWriterItem> AvailableStepWriters { get; }

        IVideoWriterItem _stepsWriter;

        public IVideoWriterItem SelectedStepsWriter
        {
            get => _stepsWriter;
            set => Set(ref _stepsWriter, value ?? AvailableStepWriters[0]);
        }

        public IEnumerable<RecorderMode> AvailableRecorderModes { get; } = Enum
            .GetValues(typeof(RecorderMode))
            .Cast<RecorderMode>();
    }
}