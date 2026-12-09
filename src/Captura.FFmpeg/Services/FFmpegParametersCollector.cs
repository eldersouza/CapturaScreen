using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Captura.FFmpeg.Models;
using Newtonsoft.Json;

namespace Captura.FFmpeg.Services
{
    /// <summary>
    /// Collects FFmpeg encoder parameters by running `ffmpeg -h encoder=<name>` for each encoder.
    /// Results are cached in ffmpeg-parameters.json for validation of Custom codec arguments.
    /// </summary>
    public class FFmpegParametersCollector
    {
        const string CacheFileName = "ffmpeg-parameters.json";

        static readonly string CachePath;

        static FFmpegParametersCollector()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "CapturaScreen");
            Directory.CreateDirectory(dir);
            CachePath = Path.Combine(dir, CacheFileName);
        }

        public static async Task<FFmpegParameters> GetParametersAsync()
        {
            return await Task.Run(() => GetParameters());
        }

        public static FFmpegParameters GetParameters()
        {
            var cached = LoadCache();

            if (cached != null)
                return cached;

            var cache = Collect();
            SaveCache(cache);

            return cache;
        }

        static FFmpegParameters LoadCache()
        {
            try
            {
                if (!File.Exists(CachePath))
                    return null;

                var json = File.ReadAllText(CachePath);
                return JsonConvert.DeserializeObject<FFmpegParameters>(json);
            }
            catch
            {
                return null;
            }
        }

        static void SaveCache(FFmpegParameters cache)
        {
            try
            {
                var json = JsonConvert.SerializeObject(cache, Formatting.Indented);
                File.WriteAllText(CachePath, json);
            }
            catch
            {
                // Best effort; failure should not break the app.
            }
        }

        static FFmpegParameters Collect()
        {
            var ffmpegPath = FFmpeg.FFmpegService.FFmpegExePath;

            if (string.IsNullOrWhiteSpace(ffmpegPath) || !File.Exists(ffmpegPath))
            {
                return new FFmpegParameters
                {
                    GeneratedAt = DateTime.Now,
                    FfmpegPath = ffmpegPath,
                    FfmpegVersion = null,
                    HardwareParameters = new HardwareParameters[0]
                };
            }

            var version = GetFfmpegVersion(ffmpegPath);

            var hardwareParams = new[]
            {
                CollectHardware(ffmpegPath, "NVIDIA NVENC", "NVENC", new[]
                {
                    ("h264_nvenc", "H.264 (NVIDIA NVENC)"),
                    ("hevc_nvenc", "H.265 (NVIDIA NVENC)"),
                    ("av1_nvenc", "AV1 (NVIDIA NVENC)")
                }),
                CollectHardware(ffmpegPath, "Intel QuickSync", "QSV", new[]
                {
                    ("h264_qsv", "H.264 (Intel QuickSync)"),
                    ("hevc_qsv", "H.265 (Intel QuickSync)"),
                    ("av1_qsv", "AV1 (Intel QuickSync)")
                }),
                CollectHardware(ffmpegPath, "AMD AMF", "AMF", new[]
                {
                    ("h264_amf", "H.264 (AMD AMF)"),
                    ("hevc_amf", "H.265 (AMD AMF)"),
                    ("av1_amf", "AV1 (AMD AMF)")
                })
            };

            return new FFmpegParameters
            {
                GeneratedAt = DateTime.Now,
                FfmpegPath = ffmpegPath,
                FfmpegVersion = version,
                HardwareParameters = hardwareParams
            };
        }

        static string GetFfmpegVersion(string ffmpegPath)
        {
            try
            {
                using (var process = new Process())
                {
                    process.StartInfo = new ProcessStartInfo
                    {
                        FileName = ffmpegPath,
                        Arguments = "-version",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true
                    };

                    process.Start();
                    var output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(5000);

                    var match = Regex.Match(output, @"ffmpeg version\s+(\S+)");
                    return match.Success ? match.Groups[1].Value : null;
                }
            }
            catch
            {
                return null;
            }
        }

        static HardwareParameters CollectHardware(string ffmpegPath, string hardwareType, string prefix, (string name, string displayName)[] encoders)
        {
            var encoderParams = new List<EncoderParams>();

            foreach (var (name, displayName) in encoders)
            {
                var paramsInfo = GetEncoderParams(ffmpegPath, name);

                if (paramsInfo != null)
                {
                    encoderParams.Add(new EncoderParams
                    {
                        Name = name,
                        DisplayName = displayName,
                        Parameters = paramsInfo.Parameters,
                        Options = paramsInfo.Options
                    });
                }
            }

            return new HardwareParameters
            {
                HardwareType = hardwareType,
                DisplayName = hardwareType,
                Encoders = encoderParams.ToArray()
            };
        }

        class EncoderParamsInfo
        {
            public string[] Parameters { get; set; }
            public string[] Options { get; set; }
        }

        static EncoderParamsInfo GetEncoderParams(string ffmpegPath, string encoderName)
        {
            try
            {
                using (var process = new Process())
                {
                    process.StartInfo = new ProcessStartInfo
                    {
                        FileName = ffmpegPath,
                        Arguments = $"-h encoder={encoderName}",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };

                    process.Start();
                    var output = process.StandardError.ReadToEnd();
                    process.WaitForExit(5000);

                    return ParseEncoderHelp(output, encoderName);
                }
            }
            catch
            {
                return null;
            }
        }

        static EncoderParamsInfo ParseEncoderHelp(string output, string encoderName)
        {
            var parameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var options = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Parse the help output to find parameters
            var inParametersSection = false;
            var inOptionsSection = false;

            using (var reader = new StringReader(output))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    // Detect parameter sections
                    if (line.Contains("Parameters:") || line.Contains("OPTIONS:"))
                    {
                        inParametersSection = line.Contains("Parameters");
                        inOptionsSection = line.Contains("OPTIONS");
                        continue;
                    }

                    // Parse parameter names (e.g., "-preset <string> (...)")
                    if (inParametersSection && line.Trim().Length > 0)
                    {
                        if (line.Trim()[0] == '-')
                        {
                            var paramName = ParseOptionName(line);
                            if (!string.IsNullOrEmpty(paramName))
                                parameters.Add(paramName);
                        }
                        else if (line.StartsWith(" ") && !line.StartsWith("  "))
                        {
                            // End of parameter section
                            inParametersSection = false;
                        }
                    }

                    // Parse option names
                    if (inOptionsSection && line.Trim().Length > 0)
                    {
                        if (line.Trim()[0] == '-')
                        {
                            var optName = ParseOptionName(line);
                            if (!string.IsNullOrEmpty(optName))
                                options.Add(optName);
                        }
                        else if (line.StartsWith(" ") && !line.StartsWith("  "))
                        {
                            inOptionsSection = false;
                        }
                    }

                    // Also look for common parameter patterns in the entire output
                    // Pattern: "-parameter_name <type> [...]"
                    var matches = Regex.Matches(
                        line, 
                        @"-\s*([a-zA-Z_][a-zA-Z0-9_]*)");
                    
                    foreach (Match match in matches)
                    {
                        var param = match.Groups[1].Value;
                        if (!string.IsNullOrEmpty(param))
                            parameters.Add($"-{param}");
                    }
                }
            }

            // Add the encoder name itself as a parameter
            parameters.Add($"-c:v {encoderName}");

            return new EncoderParamsInfo
            {
                Parameters = parameters.ToArray(),
                Options = options.ToArray()
            };
        }

        static string ParseOptionName(string line)
        {
            // Extract option name from lines like: "  -preset <string> ..." or "  -b:v bitrate"
            var match = Regex.Match(line, @"^\s*-([a-zA-Z_][a-zA-Z0-9_]*)");
            return match.Success ? $"-{match.Groups[1].Value}" : null;
        }
    }
}