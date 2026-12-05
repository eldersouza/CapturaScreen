using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Captura.Windows.Services
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class WindowsMruOrderProvider : IMruOrderProvider
    {
        public async Task<List<string>> GetMruOrderAsync(IEnumerable<string> extensions)
        {
            return await Task.Run(() =>
            {
                var allApps = new List<string>();
                var seenApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var ext in extensions)
                {
                    var apps = ReadOpenWithList(ext);
                    foreach (var app in apps)
                    {
                        if (seenApps.Add(app))
                        {
                            allApps.Add(app);
                        }
                    }
                }

                return allApps;
            });
        }

        static List<string> ReadOpenWithList(string extension)
        {
            var result = new List<string>();

            try
            {
                // Normalize extension with leading dot
                if (!extension.StartsWith("."))
                    extension = "." + extension;

                // Read from HKCU
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + extension + @"\OpenWithList"))
                {
                    if (key != null)
                    {
                        foreach (var valueName in key.GetValueNames())
                        {
                            var value = key.GetValue(valueName)?.ToString();
                            if (!string.IsNullOrEmpty(value) && value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            {
                                result.Add(value);
                            }
                        }

                        // MRUList value contains the order
                        var mruList = key.GetValue("MruList")?.ToString();
                        if (!string.IsNullOrEmpty(mruList))
                        {
                            // Parse MRU list and reorder
                            var ordered = ParseMruList(mruList, result);
                            result.Clear();
                            result.AddRange(ordered);
                        }
                    }
                }

                // Read from HKCR fallback
                if (!result.Any())
                {
                    using (var key = Registry.ClassesRoot.OpenSubKey(@"OpenWithList\" + extension))
                    {
                        if (key != null)
                        {
                            foreach (var valueName in key.GetValueNames())
                            {
                                var value = key.GetValue(valueName)?.ToString();
                                if (!string.IsNullOrEmpty(value) && value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    result.Add(value);
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Silently ignore errors
            }

            return result;
        }

        static List<string> ParseMruList(string mruList, List<string> apps)
        {
            var result = new List<string>();
            var mruEntries = mruList.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var entry in mruEntries)
            {
                var trimmed = entry.Trim();
                if (apps.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                {
                    if (!result.Any(a => a.Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
                    {
                        result.Add(trimmed);
                    }
                }
            }

            // Add any remaining apps not in MRU list
            foreach (var app in apps)
            {
                if (!result.Any(a => a.Equals(app, StringComparison.OrdinalIgnoreCase)))
                {
                    result.Add(app);
                }
            }

            return result;
        }
    }
}