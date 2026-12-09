using Captura.Video;

namespace Captura.FFmpeg
{
    class QsvH264VideoCodec : FFmpegVideoCodec, IHardwareCodec
    {
        const string Descr = "Encode to Mp4: H.264 with AAC audio using Intel QuickSync hardware encoding.\nRequires the processor to be Skylake generation or later";

        public QsvH264VideoCodec() : base("H.264/AVC + AAC (Intel QuickSync)", ".mp4", Descr) { }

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
