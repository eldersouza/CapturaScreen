namespace Captura.FFmpeg
{
    public class FFmpegOutputArgs : FFmpegArgs
    {
        string _output;

        public FFmpegOutputArgs(string Output)
        {
            _output = Output;
        }

        public void UpdateOutput(string Output)
        {
            _output = Output;
        }

        public override string GetArgs()
        {
            return base.GetArgs() + $" {_output}";
        }

        public FFmpegOutputArgs AddArg(string Arg)
        {
            Args.Add(Arg);

            return this;
        }

        public FFmpegOutputArgs AddArg<T>(string Key, T Value)
        {
            return AddArg($"-{Key} {Value}");
        }
        
        public FFmpegOutputArgs ApplyResize(int Width, int Height)
        {
            var existingVfIndex = Args.FindIndex(a => a.StartsWith("-vf "));
            if (existingVfIndex >= 0)
            {
                var existingVf = Args[existingVfIndex];
                if (existingVf.Contains("scale="))
                {
                    Args[existingVfIndex] = existingVf.Replace("scale=", $"scale={Width}:{Height}:");
                }
                else
                {
                    Args[existingVfIndex] = $"{existingVf},scale={Width}:{Height}";
                }

                return this;
            }

            return AddArg("vf", $"scale={Width}:{Height}");
        }
        
        public FFmpegOutputArgs SetVideoSize(int Width, int Height)
        {
            return AddArg("video_size", $"{Width}x{Height}");
        }

        public FFmpegOutputArgs SetFrameRate(int FrameRate)
        {
            return AddArg("r", FrameRate);
        }

        public FFmpegOutputArgs SetAudioCodec(string Codec)
        {
            return AddArg("c:a", Codec);
        }
    }
}