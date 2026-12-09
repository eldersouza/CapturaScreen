using Captura.Video;

namespace Captura.FFmpeg
{
    abstract class MkvVideoCodec : FFmpegVideoCodec
    {
        protected MkvVideoCodec(string Name, string Description, string Extension, string AudioCodecName, FFmpegAudioArgsProvider AudioProvider)
            : base(Name, Extension, Description)
        {
            AudioArgs = AudioProvider;
            _audioCodecName = AudioCodecName;
        }

        readonly string _audioCodecName;

        public override FFmpegAudioArgsProvider AudioArgsProvider => AudioArgs;

        protected FFmpegAudioArgsProvider AudioArgs { get; }

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            OutputArgs.AddArg("c:v", _audioCodecName);
        }
    }

    class MkvXvidVideoCodec : FFmpegVideoCodec
    {
        const string Descr = "Encode to Matroska: Xvid with MP3 audio using the xvid encoder.";

        public MkvXvidVideoCodec() : base("Xvid + MP3 (CPU)", ".mkv", Descr) { }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Mp3;

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            var qscale = 31 - ((WriterArgs.VideoQuality - 1) * 30) / 99;

            OutputArgs.AddArg("c:v", "libxvid")
                .AddArg("qscale:v", qscale);
        }
    }

    class MkvX264VideoCodec : FFmpegVideoCodec
    {
        const string Descr = "Encode to Matroska: H.264 with AAC audio using x264 encoder.";

        public MkvX264VideoCodec() : base("H.264/AVC + AAC (CPU)", ".mkv", Descr) { }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Aac;

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            var crf = (51 * (100 - WriterArgs.VideoQuality)) / 99;

            OutputArgs.AddArg("c:v", "libx264")
                .AddArg("crf", crf)
                .AddArg("pix_fmt", Settings.X264.PixelFormat)
                .AddArg("preset", Settings.X264.Preset);
        }
    }

    class MkvX265VideoCodec : FFmpegVideoCodec
    {
        const string Descr = "Encode to Matroska: H.265 with AAC audio using x265 encoder.";

        public MkvX265VideoCodec() : base("H.265/HEVC + AAC (CPU)", ".mkv", Descr) { }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Aac;

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            var crf = (51 * (100 - WriterArgs.VideoQuality)) / 99;

            OutputArgs.AddArg("c:v", "libx265")
                .AddArg("crf", crf)
                .AddArg("pix_fmt", Settings.X264.PixelFormat)
                .AddArg("preset", Settings.X264.Preset);
        }
    }

    class MkvNvencVideoCodec : FFmpegVideoCodec, IHardwareCodec
    {
        readonly string _ffmpegCodecName;

        public MkvNvencVideoCodec(string Name, string FFmpegCodecName)
            : base(Name, ".mkv", "Encode to Matroska with AAC audio using NVenc.")
        {
            _ffmpegCodecName = FFmpegCodecName;
        }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Aac;

        public EncoderHardwareType HardwareType => EncoderHardwareType.NvidiaNvenc;

        public string FFmpegEncoderName => _ffmpegCodecName;

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            OutputArgs.AddArg("c:v", _ffmpegCodecName)
                .AddArg("pixel_format", "yuv444p")
                .AddArg("preset", "fast");
        }
    }

    class MkvNvencHevcVideoCodec : FFmpegVideoCodec, IHardwareCodec
    {
        const string Descr = "Encode to Matroska: HEVC (H.265) with AAC audio using NVenc.";

        public MkvNvencHevcVideoCodec() : base("H.265/HEVC + AAC (NVenc)", ".mkv", Descr) { }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Aac;

        public EncoderHardwareType HardwareType => EncoderHardwareType.NvidiaNvenc;

        public string FFmpegEncoderName => "hevc_nvenc";

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            OutputArgs.AddArg("c:v", "hevc_nvenc")
                .AddArg("pixel_format", "yuv420p")
                .AddArg("preset", "fast");
        }
    }

    class MkvQsvHevcVideoCodec : FFmpegVideoCodec, IHardwareCodec
    {
        const string Descr = "Encode to Matroska: HEVC (H.265) with AAC audio using Intel QuickSync.";

        public MkvQsvHevcVideoCodec() : base("H.265/HEVC + AAC (Intel QuickSync)", ".mkv", Descr) { }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Aac;

        public EncoderHardwareType HardwareType => EncoderHardwareType.IntelQsv;

        public string FFmpegEncoderName => "hevc_qsv";

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            OutputArgs.AddArg("c:v", "hevc_qsv")
                .AddArg("load_plugin", "hevc_hw")
                .AddArg("q", 2)
                .AddArg("preset:v", "veryfast");
        }
    }
}
