using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace Captura.FFmpeg
{
    public sealed class FfmpegRunResult
    {
        public string FileName { get; set; }
        public string Arguments { get; set; }
        public string StdOut { get; set; }
        public string StdErr { get; set; }
        public int ExitCode { get; set; }
        public bool TimedOut { get; set; }
        public long ElapsedMs { get; set; }
    }

    public interface IFfmpegProcessRunner
    {
        Task<FfmpegRunResult> RunAsync(string fileName, string arguments, string workingDirectory, int timeoutMs);
    }

    public sealed class ProcessFfmpegRunner : IFfmpegProcessRunner
    {
        public async Task<FfmpegRunResult> RunAsync(string fileName, string arguments, string workingDirectory, int timeoutMs)
        {
            var result = new FfmpegRunResult
            {
                FileName = fileName,
                Arguments = arguments,
                ExitCode = -1
            };

            if (string.IsNullOrWhiteSpace(fileName))
                return result;

            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            {
                startInfo.WorkingDirectory = workingDirectory;
            }

            var sw = Stopwatch.StartNew();

            using (var process = new Process { StartInfo = startInfo })
            {
                process.Start();

                var stdoutTask = process.StandardOutput.ReadToEndAsync();
                var stderrTask = process.StandardError.ReadToEndAsync();

                var exited = await Task.Run(() => process.WaitForExit(timeoutMs)).ConfigureAwait(false);

                if (!exited)
                {
                    result.TimedOut = true;

                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                        // Ignore process termination failures.
                    }

                    try
                    {
                        process.WaitForExit(2000);
                    }
                    catch
                    {
                        // Ignore final cleanup timing issues.
                    }
                }

                result.StdOut = await stdoutTask.ConfigureAwait(false);
                result.StdErr = await stderrTask.ConfigureAwait(false);
                result.ExitCode = exited ? process.ExitCode : -1;
            }

            sw.Stop();
            result.ElapsedMs = sw.ElapsedMilliseconds;

            return result;
        }
    }
}
