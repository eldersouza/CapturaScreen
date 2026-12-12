using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Captura.Video;
using Newtonsoft.Json;

namespace Captura.FFmpeg
{
    /// <summary>
    /// Detects which hardware encoders (Intel QSV, NVIDIA NVENC, AMD AMF) and CPU encoders
    /// are available on the current machine, by performing a real 1-frame black encode test
    /// for each candidate. The result is cached in gpu-available.json.
    /// </summary>
    public class GpuEncoderDetector
    {
        const string CacheFileName = "gpu-available.json";
        const string FfmpegNotFoundMessage = "ffmpeg.exe not found";

        static readonly string CachePath;
        static readonly object Sync = new object();
        static int _retriedAfterNotFound;

        static GpuEncoderDetector()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "CapturaScreen");
            Directory.CreateDirectory(dir);
            CachePath = Path.Combine(dir, CacheFileName);
        }

        /// <summary>Candidate encoders to test, with their friendly hardware label and default args.</summary>
        static readonly (string Name, string DisplayName, string Hardware, string Family, string DefaultArgs)[] Candidates =
        {
            ("libx264",   "H.264 (CPU)",                 "CPU",          "H.264", "-crf 18 -pix_fmt yuv420p"),
            ("libx265",   "H.265 / HEVC (CPU)",          "CPU",          "H.265", "-crf 23 -pix_fmt yuv420p -tag:v hvc1"),
            ("h264_qsv",  "H.264 (Intel QuickSync)",     "Intel QSV",    "H.264", "-global_quality 18 -async_depth 1 -vf format=nv12 -bf 0"),
            ("hevc_qsv",  "H.265 / HEVC (Intel QuickSync)","Intel QSV",  "H.265", "-global_quality 20 -async_depth 1 -vf format=nv12 -tag:v hvc1 -bf 0"),
            ("h264_nvenc","H.264 (NVIDIA NVENC)",        "NVIDIA NVENC", "H.264", "-rc vbr -cq 19 -pix_fmt yuv420p -bf 0"),
            ("hevc_nvenc","H.265 / HEVC (NVIDIA NVENC)", "NVIDIA NVENC", "H.265", "-rc vbr -cq 21 -pix_fmt yuv420p -tag:v hvc1 -bf 0"),
            ("h264_amf",  "H.264 (AMD AMF)",             "AMD AMF",      "H.264", "-rc cqp -qp_i 18 -qp_p 18 -pix_fmt yuv420p"),
            ("hevc_amf",  "H.265 / HEVC (AMD AMF)",      "AMD AMF",      "H.265", "-rc cqp -qp_i 20 -qp_p 20 -pix_fmt yuv420p -tag:v hvc1")
        };

        /// <summary>
        /// Loads the detection result. If the cache file exists it is read; otherwise the
        /// detection is executed, saved, and returned. Runs asynchronously off the UI thread.
        /// </summary>
        public Task<GpuAvailableCache> GetCacheAsync(bool forceRefresh = false)
        {
            return Task.Run(() => GetCache(forceRefresh));
        }

        /// <summary>
        /// Synchronous version of <see cref="GetCacheAsync"/>.
        /// </summary>
        public GpuAvailableCache GetCache(bool forceRefresh = false)
        {
            lock (Sync)
            {
                if (!forceRefresh)
                {
                    var cached = LoadCache();

                    if (cached != null)
                    {
                        if (ShouldRetryAfterFfmpegNotFound(cached))
                        {
                            var refreshed = Detect();
                            SaveCache(refreshed);
                            return refreshed;
                        }

                        return cached;
                    }
                }

                var cache = Detect();
                SaveCache(cache);

                return cache;
            }
        }

        /// <summary>Returns the available encoder names (cached). Triggers detection if no cache exists.</summary>
        public Task<HashSet<string>> GetAvailableEncoderNamesAsync()
        {
            return Task.Run(() => GetCache().GetAvailableEncoderNames());
        }

        static GpuAvailableCache LoadCache()
        {
            try
            {
                if (!File.Exists(CachePath))
                    return null;

                var json = File.ReadAllText(CachePath);

                return JsonConvert.DeserializeObject<GpuAvailableCache>(json);
            }
            catch
            {
                return null;
            }
        }

        static void SaveCache(GpuAvailableCache cache)
        {
            try
            {
                var json = JsonConvert.SerializeObject(cache, Formatting.Indented);
                File.WriteAllText(CachePath, json);
            }
            catch
            {
                // Cache is best-effort; failure to save should not break the app.
            }
        }

        static bool ShouldRetryAfterFfmpegNotFound(GpuAvailableCache cached)
        {
            if (cached?.Results == null || cached.Results.Count == 0)
                return false;

            var hasNotFound = cached.Results.Any(result =>
                string.Equals(result.ErrorSummary, FfmpegNotFoundMessage, StringComparison.Ordinal));

            if (!hasNotFound)
                return false;

            // Only one retry attempt per process (consume the slot up front so we never
            // loop/wait repeatedly on machines where ffmpeg is genuinely unavailable).
            if (Interlocked.CompareExchange(ref _retriedAfterNotFound, 1, 0) != 0)
                return false;

            // Retry only when ffmpeg is now resolvable (locator/startup may have fixed it).
            // Wait briefly to tolerate the startup race (locator running in background).
            if (!WaitForFfmpegResolvable(TimeSpan.FromSeconds(10)))
                return false;

            return true;
        }

        static bool WaitForFfmpegResolvable(TimeSpan timeout)
        {
            if (IsFfmpegResolvable())
                return true;

            var sw = Stopwatch.StartNew();

            while (sw.Elapsed < timeout)
            {
                Thread.Sleep(250);

                if (IsFfmpegResolvable())
                    return true;
            }

            return false;
        }

        static bool IsFfmpegResolvable()
        {
            try
            {
                var path = FFmpegService.FFmpegExePath;
                return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
            }
            catch
            {
                return false;
            }
        }

        static GpuAvailableCache Detect()
        {
            var ffmpegPath = FFmpegService.FFmpegExePath;

            var cache = new GpuAvailableCache
            {
                GeneratedAt = DateTime.Now,
                FfmpegPath = ffmpegPath,
                TestMethod = "Encode real de 1 frame preto (lavfi color=black:s=640x360:r=30, vframes=1) com -f null -"
            };

            var results = new List<EncoderResult>();

            foreach (var candidate in Candidates)
            {
                results.Add(TestEncoder(ffmpegPath, candidate));
            }

            cache.Results = results;
            cache.CandidatesTotal = results.Count;
            cache.AvailableCount = results.Count(M => M.Available);
            cache.UnavailableCount = results.Count(M => !M.Available);
            cache.AvailableEncoders = results.Where(M => M.Available).Select(M => M.Name).ToList();

            return cache;
        }

        static EncoderResult TestEncoder(string ffmpegPath, (string Name, string DisplayName, string Hardware, string Family, string DefaultArgs) candidate)
        {
            var result = new EncoderResult
            {
                Name = candidate.Name,
                DisplayName = candidate.DisplayName,
                HardwareType = candidate.Hardware,
                CodecFamily = candidate.Family,
                DefaultArgs = candidate.DefaultArgs
            };

            if (string.IsNullOrWhiteSpace(ffmpegPath) || !File.Exists(ffmpegPath))
            {
                result.Available = false;
                result.ExitCode = -1;
                result.ErrorSummary = "ffmpeg.exe not found";
                return result;
            }

            var arguments =
                $"-hide_banner -y -f lavfi -i color=black:s=640x360:r=30 " +
                $"-frames:v 1 -c:v {candidate.Name} {candidate.DefaultArgs} -f null -";

            var sw = Stopwatch.StartNew();

            try
            {
                using (var process = new Process())
                {
                    process.StartInfo = new ProcessStartInfo
                    {
                        FileName = ffmpegPath,
                        Arguments = arguments,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true
                    };

                    process.Start();

                    var stderr = process.StandardError.ReadToEnd();

                    // Give the process a bounded time to finish a 1-frame encode.
                    if (!process.WaitForExit(15000))
                    {
                        try { process.Kill(); } catch { }
                        result.Available = false;
                        result.ExitCode = -1;
                        result.ErrorSummary = "Timed out during detection";
                        sw.Stop();
                        result.ElapsedMs = sw.ElapsedMilliseconds;
                        return result;
                    }

                    sw.Stop();
                    result.ElapsedMs = sw.ElapsedMilliseconds;
                    result.ExitCode = process.ExitCode;
                    result.ListedByFfmpeg = true;
                    result.Available = process.ExitCode == 0;

                    if (!result.Available && !string.IsNullOrWhiteSpace(stderr))
                    {
                        result.ErrorSummary = Summarize(stderr);
                    }
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.ElapsedMs = sw.ElapsedMilliseconds;
                result.Available = false;
                result.ExitCode = -1;
                result.ErrorSummary = ex.Message;
            }

            return result;
        }

        static string Summarize(string stderr)
        {
            if (string.IsNullOrWhiteSpace(stderr))
                return null;

            // Keep the most relevant lines (errors).
            var lines = stderr
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(M => M.Trim())
                .Where(M => M.Length > 0)
                .ToList();

            var errorLines = lines
                .Where(M => M.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
                            || M.IndexOf("cannot", StringComparison.OrdinalIgnoreCase) >= 0
                            || M.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();

            var chosen = errorLines.Count > 0 ? errorLines : lines;

            var summary = string.Join("  ", chosen);

            return summary.Length > 300 ? summary.Substring(0, 300) + "..." : summary;
        }
    }
}
