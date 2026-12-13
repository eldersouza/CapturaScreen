using System.Collections.Generic;

namespace Captura.FFmpeg
{
    public class HardwareDefinition
    {
        public HardwareDefinition(string hardwareType, string displayName, List<EncoderDefinition> encoders)
        {
            HardwareType = hardwareType;
            DisplayName = displayName;
            Encoders = encoders;
        }

        public string HardwareType { get; }
        public string DisplayName { get; }
        public List<EncoderDefinition> Encoders { get; }
    }

    public class EncoderDefinition
    {
        public EncoderDefinition(string name, string displayName)
        {
            Name = name;
            DisplayName = displayName;
        }

        public string Name { get; }
        public string DisplayName { get; }
    }

    public static class FFmpegEncoderCatalog
    {
        public static readonly IReadOnlyList<HardwareDefinition> Default = new[]
        {
            new HardwareDefinition(
                "NVIDIA NVENC",
                "NVIDIA NVENC",
                new List<EncoderDefinition>
                {
                    new EncoderDefinition("h264_nvenc", "H.264 (NVIDIA NVENC)"),
                    new EncoderDefinition("hevc_nvenc", "H.265 / HEVC (NVIDIA NVENC)"),
                    new EncoderDefinition("av1_nvenc", "AV1 (NVIDIA NVENC)")
                }),
            new HardwareDefinition(
                "Intel QSV",
                "Intel QSV",
                new List<EncoderDefinition>
                {
                    new EncoderDefinition("h264_qsv", "H.264 (Intel QuickSync)"),
                    new EncoderDefinition("hevc_qsv", "H.265 / HEVC (Intel QuickSync)"),
                    new EncoderDefinition("av1_qsv", "AV1 (Intel QuickSync)")
                }),
            new HardwareDefinition(
                "AMD AMF",
                "AMD AMF",
                new List<EncoderDefinition>
                {
                    new EncoderDefinition("h264_amf", "H.264 (AMD AMF)"),
                    new EncoderDefinition("hevc_amf", "H.265 / HEVC (AMD AMF)"),
                    new EncoderDefinition("av1_amf", "AV1 (AMD AMF)")
                })
        };
    }
}
