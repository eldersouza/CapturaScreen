using Captura.Video;

namespace Captura.FFmpeg
{
    class MkvQsvH264VideoCodec : FFmpegVideoCodec, IHardwareCodec
    {
        const string Descr = "Encode to Matroska: H.264 with AAC audio using Intel QuickSync hardware encoding.";

        public MkvQsvH264VideoCodec() : base("H.264/AVC + AAC (Intel QuickSync)", ".mkv", Descr) { }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Aac;

        public EncoderHardwareType HardwareType => EncoderHardwareType.IntelQsv;

        public string FFmpegEncoderName => "h264_qsv";

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            OutputArgs.AddArg("c:v", "h264_qsv")
                .AddArg("global_quality", 15)
                .AddArg("pix_fmt", "nv12")
                .AddArg("preset", "veryfast");
        }
    }
}
