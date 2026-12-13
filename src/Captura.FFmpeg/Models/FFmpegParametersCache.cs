using System;
using System.Collections.Generic;

namespace Captura.FFmpeg
{
    public static class EncoderParameterStatus
    {
        public const string Ok = "Ok";
        public const string UnknownEncoder = "UnknownEncoder";
        public const string Failed = "Failed";
    }

    public class FFmpegParametersCache
    {
        public int SchemaVersion { get; set; }
        public DateTime GeneratedAt { get; set; }
        public string FfmpegPath { get; set; }
        public string FfmpegVersion { get; set; }
        public List<HardwareParameters> HardwareParameters { get; set; } = new List<HardwareParameters>();
    }

    public class HardwareParameters
    {
        public string HardwareType { get; set; }
        public string DisplayName { get; set; }
        public List<EncoderParameters> Encoders { get; set; } = new List<EncoderParameters>();
    }

    public class EncoderParameters
    {
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string Status { get; set; }
        public string Error { get; set; }
        public List<EncoderParameter> Parameters { get; set; } = new List<EncoderParameter>();
    }

    public class EncoderParameter
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public string Flags { get; set; }
        public string Description { get; set; }
        public List<EncoderParameterValue> Values { get; set; } = new List<EncoderParameterValue>();
    }

    public class EncoderParameterValue
    {
        public string Name { get; set; }
        public string Value { get; set; }
        public string Flags { get; set; }
        public string Description { get; set; }
    }
}
