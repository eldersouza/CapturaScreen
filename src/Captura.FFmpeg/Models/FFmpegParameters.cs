using System;
using System.Collections.Generic;

namespace Captura.FFmpeg.Models
{
    /// <summary>
    /// Contains the FFmpeg encoder parameters collected from the FFmpeg binary at startup.
    /// This data is saved to %APPDATA%\CapturaScreen\ffmpeg-parameters.json for validation.
    /// </summary>
    public class FFmpegParameters
    {
        public DateTime GeneratedAt { get; set; }
        public string FfmpegPath { get; set; }
        public string FfmpegVersion { get; set; }
        public HardwareParameters[] HardwareParameters { get; set; }
    }

    public class HardwareParameters
    {
        public string HardwareType { get; set; } // "NVIDIA NVENC", "Intel QuickSync", "AMD AMF", "CPU"
        public string DisplayName { get; set; }
        public EncoderParams[] Encoders { get; set; }
    }

    public class EncoderParams
    {
        public string Name { get; set; }        // encoder name, e.g., "h264_nvenc"
        public string DisplayName { get; set; } // e.g., "H.264 (NVIDIA NVENC)"
        public string[] Parameters { get; set; } // List of available parameters
        public string[] Options { get; set; }   // List of available options (key=value)
    }
}