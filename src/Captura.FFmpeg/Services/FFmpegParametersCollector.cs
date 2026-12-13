using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Captura.FFmpeg
{
    public sealed class FFmpegParametersCollector
    {
        public const int CurrentSchemaVersion = 1;
        public const string CacheFileName = "ffmpeg-parameters.json";
        public const string FfmpegNotFoundMessage = "ffmpeg.exe not found";
        public const int DefaultTimeoutMs = 10000;

        static readonly Regex VersionRegex = new Regex(
            @"ffmpeg version\s+(?<version>\S+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly Regex UnknownCodecRegex = new Regex(
            @"Codec '(?<name>[^']+)' is not recognized by FFmpeg",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        readonly string _cachePath;
        readonly Func<string> _ffmpegPathProvider;
        readonly IFfmpegProcessRunner _runner;
        readonly IReadOnlyList<HardwareDefinition> _catalogue;
        readonly int _timeoutMs;
        readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        public FFmpegParametersCollector(
            string cachePath,
            Func<string> ffmpegPathProvider,
            IFfmpegProcessRunner runner = null,
            IReadOnlyList<HardwareDefinition> catalogue = null,
            int timeoutMs = DefaultTimeoutMs)
        {
            if (string.IsNullOrWhiteSpace(cachePath))
                throw new ArgumentException("cachePath is required", nameof(cachePath));

            if (ffmpegPathProvider == null)
                throw new ArgumentNullException(nameof(ffmpegPathProvider));

            _cachePath = cachePath;
            _ffmpegPathProvider = ffmpegPathProvider;
            _runner = runner ?? new ProcessFfmpegRunner();
            _catalogue = catalogue ?? FFmpegEncoderCatalog.Default;
            _timeoutMs = timeoutMs > 0 ? timeoutMs : DefaultTimeoutMs;
        }

        public string CachePath => _cachePath;

        public static string GetDefaultCachePath()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "CapturaScreen", CacheFileName);
        }

        public async Task<FFmpegParametersCache> GetParametersAsync(bool forceRefresh = false)
        {
            await _gate.WaitAsync().ConfigureAwait(false);

            try
            {
                return await GetParametersCoreAsync(forceRefresh).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Trace.WriteLine("[FFmpegParametersCollector] " + ex);
                return null;
            }
            finally
            {
                _gate.Release();
            }
        }

        public Task<FFmpegParametersCache> RefreshAsync()
        {
            return GetParametersAsync(true);
        }

        async Task<FFmpegParametersCache> GetParametersCoreAsync(bool forceRefresh)
        {
            var ffmpegPath = _ffmpegPathProvider();

            if (!IsUsablePath(ffmpegPath))
            {
                Trace.WriteLine("[FFmpegParametersCollector] " + FfmpegNotFoundMessage);
                return null;
            }

            var ffmpegVersion = await GetVersionAsync(ffmpegPath).ConfigureAwait(false);

            if (!forceRefresh)
            {
                var cached = LoadCache();

                if (cached != null && IsVersionMatch(cached.FfmpegVersion, ffmpegVersion))
                    return cached;
            }

            var collected = await CollectAsync(ffmpegPath, ffmpegVersion).ConfigureAwait(false);
            SaveCache(collected);
            return collected;
        }

        static bool IsUsablePath(string path)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
            }
            catch
            {
                return false;
            }
        }

        async Task<string> GetVersionAsync(string ffmpegPath)
        {
            var run = await _runner.RunAsync(
                ffmpegPath,
                "-hide_banner -version",
                Path.GetDirectoryName(ffmpegPath),
                _timeoutMs).ConfigureAwait(false);

            if (run.TimedOut)
                return null;

            var text = CombineOutput(run);
            var match = VersionRegex.Match(text);

            if (match.Success)
                return match.Groups["version"].Value.Trim();

            var firstLine = SplitLines(text).FirstOrDefault();
            return firstLine == null ? null : firstLine.Trim();
        }

        async Task<FFmpegParametersCache> CollectAsync(string ffmpegPath, string ffmpegVersion)
        {
            var result = new FFmpegParametersCache
            {
                SchemaVersion = CurrentSchemaVersion,
                GeneratedAt = DateTime.Now,
                FfmpegPath = ffmpegPath,
                FfmpegVersion = ffmpegVersion
            };

            foreach (var hardware in _catalogue)
            {
                var hardwareResult = new HardwareParameters
                {
                    HardwareType = hardware.HardwareType,
                    DisplayName = hardware.DisplayName
                };

                foreach (var encoder in hardware.Encoders)
                {
                    hardwareResult.Encoders.Add(await CollectEncoderAsync(ffmpegPath, encoder).ConfigureAwait(false));
                }

                result.HardwareParameters.Add(hardwareResult);
            }

            return result;
        }

        async Task<EncoderParameters> CollectEncoderAsync(string ffmpegPath, EncoderDefinition encoder)
        {
            var result = new EncoderParameters
            {
                Name = encoder.Name,
                DisplayName = encoder.DisplayName,
                Status = EncoderParameterStatus.Failed
            };

            FfmpegRunResult run;

            try
            {
                run = await _runner.RunAsync(
                    ffmpegPath,
                    "-hide_banner -h encoder=" + encoder.Name,
                    Path.GetDirectoryName(ffmpegPath),
                    _timeoutMs).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                result.Status = EncoderParameterStatus.Failed;
                result.Error = ex.Message;
                return result;
            }

            if (run.TimedOut)
            {
                result.Status = EncoderParameterStatus.Failed;
                result.Error = "Timed out after " + _timeoutMs + " ms";
                return result;
            }

            if (run.ExitCode != 0)
            {
                result.Status = EncoderParameterStatus.Failed;
                result.Error = Summarize(CombineOutput(run));
                return result;
            }

            var helpText = ChooseHelpText(run);
            var unknown = UnknownCodecRegex.Match(helpText);

            if (unknown.Success || !FFmpegParameterParser.HasAvOptionsBlock(helpText))
            {
                result.Status = EncoderParameterStatus.UnknownEncoder;
                result.Error = FirstMeaningfulLine(helpText) ?? "Encoder has no AVOptions block in this FFmpeg build";
                result.Parameters = new List<EncoderParameter>();
                return result;
            }

            result.Status = EncoderParameterStatus.Ok;
            result.Parameters = FFmpegParameterParser.ParseAvOptions(helpText);
            result.Error = null;

            return result;
        }

        static string ChooseHelpText(FfmpegRunResult run)
        {
            var stdout = run.StdOut ?? string.Empty;
            var stderr = run.StdErr ?? string.Empty;

            if (FFmpegParameterParser.HasAvOptionsBlock(stdout))
                return stdout;

            if (FFmpegParameterParser.HasAvOptionsBlock(stderr))
                return stderr;

            if (stdout.Length > 0 && stderr.Length > 0)
                return stdout + Environment.NewLine + stderr;

            return stdout.Length > 0 ? stdout : stderr;
        }

        static string CombineOutput(FfmpegRunResult run)
        {
            var stdout = run.StdOut ?? string.Empty;
            var stderr = run.StdErr ?? string.Empty;

            if (stdout.Length == 0)
                return stderr;

            if (stderr.Length == 0)
                return stdout;

            return stdout + Environment.NewLine + stderr;
        }

        static IEnumerable<string> SplitLines(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return Enumerable.Empty<string>();

            return text
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
                .Select(M => M.Trim())
                .Where(M => M.Length > 0);
        }

        static string FirstMeaningfulLine(string text)
        {
            return SplitLines(text).FirstOrDefault();
        }

        static string Summarize(string text)
        {
            var lines = SplitLines(text).ToList();

            if (lines.Count == 0)
                return null;

            var relevant = lines
                .Where(M => M.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
                    || M.IndexOf("cannot", StringComparison.OrdinalIgnoreCase) >= 0
                    || M.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0
                    || M.IndexOf("not recognized", StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();

            var chosen = relevant.Count > 0 ? relevant : lines;
            var summary = string.Join("  ", chosen);
            return summary.Length > 300 ? summary.Substring(0, 300) + "..." : summary;
        }

        static bool IsVersionMatch(string cachedVersion, string currentVersion)
        {
            if (string.IsNullOrWhiteSpace(cachedVersion) || string.IsNullOrWhiteSpace(currentVersion))
                return false;

            return string.Equals(cachedVersion, currentVersion, StringComparison.Ordinal);
        }

        FFmpegParametersCache LoadCache()
        {
            try
            {
                if (!File.Exists(_cachePath))
                    return null;

                var json = File.ReadAllText(_cachePath);
                var cache = JsonConvert.DeserializeObject<FFmpegParametersCache>(json);

                if (cache == null)
                    return null;

                if (cache.SchemaVersion != CurrentSchemaVersion)
                    return null;

                if (cache.HardwareParameters == null)
                    return null;

                return cache;
            }
            catch
            {
                return null;
            }
        }

        void SaveCache(FFmpegParametersCache cache)
        {
            try
            {
                var dir = Path.GetDirectoryName(_cachePath);

                if (!string.IsNullOrWhiteSpace(dir))
                    Directory.CreateDirectory(dir);

                var json = JsonConvert.SerializeObject(cache, Formatting.Indented);
                var tempPath = _cachePath + ".tmp";
                var utf8 = new UTF8Encoding(false);

                File.WriteAllText(tempPath, json, utf8);

                if (File.Exists(_cachePath))
                {
                    try
                    {
                        File.Replace(tempPath, _cachePath, null);
                    }
                    catch
                    {
                        File.Copy(tempPath, _cachePath, true);
                        File.Delete(tempPath);
                    }
                }
                else
                {
                    File.Move(tempPath, _cachePath);
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine("[FFmpegParametersCollector] failed to save cache: " + ex);

                try
                {
                    var tempPath = _cachePath + ".tmp";
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch
                {
                    // Ignore cleanup failures.
                }
            }
        }
    }
}
