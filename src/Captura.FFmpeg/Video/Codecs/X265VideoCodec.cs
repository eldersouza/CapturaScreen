using Captura.Video;

namespace Captura.FFmpeg
{
    class X265VideoCodec : FFmpegVideoCodec
    {
        const string Descr = "Encode to Mp4: H.265 with AAC audio using x265 encoder.";

        public X265VideoCodec() : base("H.265/HEVC + AAC (CPU)", ".mp4", Descr) { }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Aac;

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            // quality: 51 (lowest) to 0 (highest)
            var crf = (51 * (100 - WriterArgs.VideoQuality)) / 99;

            // -c:v libx265 -crf 23 -pix_fmt yuv420p -preset veryfast -tag:v hvc1
            OutputArgs.AddArg("c:v", "libx265")
                .AddArg("crf", crf)
                .AddArg("pix_fmt", Settings.X264.PixelFormat)
                .AddArg("preset", Settings.X264.Preset)
                .AddArg("tag:v", "hvc1");
        }
    }
}
