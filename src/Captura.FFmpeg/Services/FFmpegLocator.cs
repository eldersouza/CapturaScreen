using System;
using System.IO;
using System.Threading.Tasks;

namespace Captura.FFmpeg
{
    /// <summary>
    /// Locates ffmpeg.exe when no explicit FFmpeg folder is configured and
    /// stores the resolved folder in <see cref="FFmpegSettings.FolderPath"/>.
    /// </summary>
    public class FFmpegLocator
    {
        const string ExeName = "ffmpeg.exe";

        readonly FFmpegSettings _settings;

        public FFmpegLocator(FFmpegSettings Settings)
        {
            _settings = Settings;
        }

        /// <summary>
        /// Runs <see cref="EnsureLocated"/> on a background thread.
        /// Safe to call from the UI thread during startup.
        /// </summary>
        public Task EnsureLocatedAsync() => Task.Run(() => EnsureLocated());

        /// <summary>
        /// Resolves ffmpeg.exe and fills <see cref="FFmpegSettings.FolderPath"/>
        /// only when it is empty. Never overwrites an existing configured value.
        /// </summary>
        public void EnsureLocated()
        {
            try
            {
                var configured = _settings.FolderPath;

                // A non-empty FolderPath means the user (or a previous detection)
                // configured it explicitly. Do not overwrite.
                if (!string.IsNullOrWhiteSpace(configured))
                    return;

                var found = FindOnPath() ?? FindInKnownLocations();

                if (found != null)
                {
                    // Re-check: only fill when still empty (avoid racing a manual change).
                    if (string.IsNullOrWhiteSpace(_settings.FolderPath))
                        _settings.FolderPath = found;
                }
            }
            catch
            {
                // Best-effort: location failure must not break startup.
            }
        }

        static string FindOnPath()
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(pathEnv))
                return null;

            foreach (var raw in pathEnv.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                try
                {
                    var dir = raw.Trim().Trim('"');
                    if (dir.Length == 0)
                        continue;

                    if (File.Exists(Path.Combine(dir, ExeName)))
                        return dir;
                }
                catch
                {
                    // Ignore malformed PATH entries.
                }
            }

            return null;
        }

        static string FindInKnownLocations()
        {
            foreach (var dir in KnownLocationCandidates())
            {
                if (string.IsNullOrWhiteSpace(dir))
                    continue;

                try
                {
                    if (File.Exists(Path.Combine(dir, ExeName)))
                        return dir;
                }
                catch
                {
                    // Ignore inaccessible candidates.
                }
            }

            return null;
        }

        static string[] KnownLocationCandidates()
        {
            // Order: well-known install locations, then app-local locations
            // (kept compatible with FFmpegService/AppDir/LibDir lookup).
            return new[]
            {
                @"c:\ffmpeg\bin",
                @"c:\ffmpeg",
                ServiceProvider.LibDir,
                ServiceProvider.AppDir
            };
        }
    }
}
