using System;
using System.Collections.Generic;
using System.Linq;

namespace Captura.Video
{
    /// <summary>
    /// Cached result of the GPU/hardware encoder detection (gpu-available.json).
    /// </summary>
    public class GpuAvailableCache
    {
        public DateTime GeneratedAt { get; set; }
        public string FfmpegPath { get; set; }
        public string TestMethod { get; set; }
        public int CandidatesTotal { get; set; }
        public int AvailableCount { get; set; }
        public int UnavailableCount { get; set; }
        public List<EncoderResult> Results { get; set; } = new List<EncoderResult>();
        public List<string> AvailableEncoders { get; set; } = new List<string>();

        /// <summary>
        /// Returns the set of encoder names that are available (case-insensitive).
        /// CPU software encoders (libx264, libx265, libxvid...) are always available.
        /// </summary>
        public HashSet<string> GetAvailableEncoderNames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (AvailableEncoders != null)
            {
                foreach (var name in AvailableEncoders)
                {
                    if (!string.IsNullOrWhiteSpace(name))
                        set.Add(name.Trim());
                }
            }

            if (Results != null)
            {
                foreach (var r in Results.Where(M => M.Available))
                {
                    if (!string.IsNullOrWhiteSpace(r.Name))
                        set.Add(r.Name.Trim());
                }
            }

            return set;
        }

        /// <summary>
        /// Checks whether the given ffmpeg encoder name is available.
        /// </summary>
        public bool IsEncoderAvailable(string ffmpegEncoderName)
        {
            if (string.IsNullOrWhiteSpace(ffmpegEncoderName))
                return false;

            return GetAvailableEncoderNames().Contains(ffmpegEncoderName.Trim());
        }

        /// <summary>
        /// Checks whether the given hardware backend is available (i.e. at least one of its encoders is available).
        /// </summary>
        public bool IsHardwareAvailable(EncoderHardwareType hardwareType)
        {
            if (hardwareType == EncoderHardwareType.Cpu)
                return true;

            var results = Results ?? new List<EncoderResult>();

            return results.Any(M => M.Available
                && MapHardware(M.HardwareType) == hardwareType);
        }

        public static EncoderHardwareType MapHardware(string hardwareType)
        {
            if (string.IsNullOrWhiteSpace(hardwareType))
                return EncoderHardwareType.Cpu;

            if (hardwareType.IndexOf("qsv", StringComparison.OrdinalIgnoreCase) >= 0
                || hardwareType.IndexOf("intel", StringComparison.OrdinalIgnoreCase) >= 0)
                return EncoderHardwareType.IntelQsv;

            if (hardwareType.IndexOf("nvenc", StringComparison.OrdinalIgnoreCase) >= 0
                || hardwareType.IndexOf("nvidia", StringComparison.OrdinalIgnoreCase) >= 0)
                return EncoderHardwareType.NvidiaNvenc;

            if (hardwareType.IndexOf("amf", StringComparison.OrdinalIgnoreCase) >= 0
                || hardwareType.IndexOf("amd", StringComparison.OrdinalIgnoreCase) >= 0)
                return EncoderHardwareType.AmdAmf;

            return EncoderHardwareType.Cpu;
        }
    }

    public class EncoderResult
    {
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string HardwareType { get; set; }
        public string CodecFamily { get; set; }
        public string DefaultArgs { get; set; }
        public bool Available { get; set; }
        public bool ListedByFfmpeg { get; set; }
        public int ExitCode { get; set; }
        public long ElapsedMs { get; set; }
        public string ErrorSummary { get; set; }
    }
}
