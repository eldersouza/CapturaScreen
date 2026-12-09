using Captura.Video;

namespace Captura.FFmpeg
{
    class QsvHevcVideoCodec : FFmpegVideoCodec, IHardwareCodec
    {
        const string Descr = "Encode to Mp4: HEVC (H.265) with AAC audio using Intel QuickSync hardware encoding.\nRequires the processor to be Skylake generation or later";

        public QsvHevcVideoCodec() : base("H.265/HEVC + AAC (Intel QuickSync)", ".mp4", Descr) { }

        public override FFmpegAudioArgsProvider AudioArgsProvider => FFmpegAudioItem.Aac;

        public EncoderHardwareType HardwareType => EncoderHardwareType.IntelQsv;

        public string FFmpegEncoderName => "hevc_qsv";

        public override void Apply(FFmpegSettings Settings, VideoWriterArgs WriterArgs, FFmpegOutputArgs OutputArgs)
        {
            OutputArgs.AddArg("c:v", "hevc_qsv")
                //.AddArg("load_plugin", "hevc_hw")
                //.AddArg("q", 2)
                //.AddArg("preset:v", "veryfast");
                // .AddArg("preset:v", "veryfast")
                // .AddArg("pix_fmt", "nv12")
                // .AddArg("pix_fmt", Settings.X264.PixelFormat)
                .AddArg("global_quality", 16)
                .AddArg("async_depth", "1") // force queue sync
                .AddArg("preset", Settings.X264.Preset)
                // .AddArg("vf", "format=nv12")
                // .AddArg("vf", "scale=in_color_matrix=bt601:out_color_matrix=bt709,format=nv12")
                // .AddArg("vf", "scale=in_color_matrix=bt601:in_range=pc:out_color_matrix=bt709:out_range=tv,format=nv12")
                // .AddArg("vf", "scale=out_color_matrix=bt709:flags=lanczos,format=nv12")
                
                .AddArg("vf", "scale=in_range=pc:out_color_matrix=bt709:out_range=tv:flags=lanczos,format=nv12") // flags=lanczos - more cpu process, better quality (mainly text)
                // .AddArg("vf", "scale=in_range=pc:out_color_matrix=bt709:out_range=tv,format=nv12") // flags=bicubic - less cpu process, good quality 
                .AddArg("colorspace", "bt709")
                .AddArg("color_primaries", "bt709")
                .AddArg("color_trc", "bt709")
                .AddArg("color_range", "tv")
                .AddArg("bf", "0");
// -framerate 20 -f rawvideo -pix_fmt nv12 -video_size 1920x1080 -i \\.\pipe\... -f s16le -c:a pcm_s16le -ar 44100 -ac 2 -i \\.\pipe\... -r 20 -vf "scale=in_color_matrix=bt601:out_color_matrix=bt709,format=nv12" -colorspace bt709 -color_primaries bt709 -color_trc bt709 -c:v hevc_qsv -global_quality 18 -async_depth 1 -preset:v slow -bf 0 -c:a aac -b:a 128k "saida.mp4"
        }
    }
}