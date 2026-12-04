using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Captura.Models;
using Newtonsoft.Json;

namespace Captura.Windows.Services
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class Win32EditorDetector : IImageEditorDetector
    {
        readonly string _cachePath;

        public Win32EditorDetector()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "CapturaScreen");
            Directory.CreateDirectory(dir);
            _cachePath = Path.Combine(dir, "editor-cache.json");
        }

        public async Task<IReadOnlyList<EditorInfo>> DetectAsync(IEnumerable<string> extensions)
        {
            // Try cache first
            var cached = LoadCache();
            if (cached != null && (DateTime.Now - cached.Timestamp).TotalHours < 24)
            {
                return cached.Editors;
            }

            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase);
            var extList = extensions.ToList();

            foreach (var ext in extList)
            {
                
                // 1. System default via AssocQueryString
                AddSystemDefault(ext, editors);

                // 2. User's "Open With" list (MRU)
                AddOpenWithList(ext, editors);
            }

            var result = editors.Values.OrderBy(e => e.NomeAmigavel).ToList();

            // Fallback: always check common editor locations to supplement detected editors
            AddFallbackEditors(editors);
            result = editors.Values.OrderBy(e => e.NomeAmigavel).ToList();

            SaveCache(result);
            return result;
        }

        void AddSystemDefault(string extension, Dictionary<string, EditorInfo> editors)
        {
            try
            {
                // Get friendly name
                var friendlyName = AssocQueryString(extension, AssocStr.ASSOCSTR_FRIENDLYAPPNAME);

                if (string.IsNullOrWhiteSpace(friendlyName))
                    return;

                // Get executable path
                var exePath = AssocQueryString(extension, AssocStr.ASSOCSTR_EXECUTABLE);

                if (string.IsNullOrWhiteSpace(exePath))
                    return;

                // Clean up the executable path (remove quotes, parameters)
                exePath = CleanExePath(exePath);

                if (!File.Exists(exePath))
                    return;

                var key = exePath.ToLowerInvariant();
                if (!editors.ContainsKey(key))
                {
                    editors[key] = new EditorInfo
                    {
                        NomeAmigavel = friendlyName,
                        CaminhoExe = exePath,
                        IsCustom = false
                    };
                }
            }
            catch (Exception ex)
            {

            }
        }

        void AddOpenWithList(string extension, Dictionary<string, EditorInfo> editors)
        {
            try
            {
                var regPath = $@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{extension}\OpenWithList";

                
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(regPath);
                if (key == null)
                {

                    return;
                }

                var valueNames = key.GetValueNames();

                
                foreach (var valueName in valueNames)
                {
                    if (valueName == "MRUList")
                        continue;

                    var appName = key.GetValue(valueName) as string;

                    if (string.IsNullOrWhiteSpace(appName))
                        continue;

                    // The OpenWithList stores executable names (e.g., "firefox.exe", "mspaint.exe")
                    // Resolve to full path
                    var exePath = ResolveAppNameToExe(appName);

                    if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                        continue;

                    var friendlyName = GetFriendlyNameFromExe(appName, exePath);
                    var keyLower = exePath.ToLowerInvariant();

                    if (!editors.ContainsKey(keyLower))
                    {
                        editors[keyLower] = new EditorInfo
                        {
                            NomeAmigavel = friendlyName,
                            CaminhoExe = exePath,
                            IsCustom = false
                        };

                    }
                }
            }
            catch (Exception ex)
            {

            }
        }

        string ResolveAppNameToExe(string appName)
        {
            try
            {

                // If it's already a full path
                if (appName.Contains("\\") && File.Exists(appName))
                {

                    return appName;
                }

                // If it's just an executable name, search in PATH and known locations
                if (!appName.Contains("\\"))
                {
                    // Check PATH environment variable
                    var pathEnv = Environment.GetEnvironmentVariable("PATH");
                    if (!string.IsNullOrEmpty(pathEnv))
                    {
                        foreach (var dir in pathEnv.Split(';'))
                        {
                            try
                            {
                                var fullPath = Path.Combine(dir, appName);
                                if (File.Exists(fullPath))
                                {

                                    return fullPath;
                                }
                            }
                            catch { }
                        }
                    }

                    // Check common program locations
                    var commonPaths = new[]
                    {
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                    };

                    foreach (var basePath in commonPaths)
                    {
                        try
                        {
                            if (Directory.Exists(basePath))
                            {
                                var matches = Directory.GetFiles(basePath, appName, SearchOption.AllDirectories);
                                if (matches.Length > 0)
                                {

                                    return matches[0];
                                }
                            }
                        }
                        catch { }
                    }
                }

                // Also check the Application key in FileExts for the actual ProgID
                // This is a fallback - we could also look up the ProgID from the UserChoice key
                return null;
            }
            catch (Exception ex)
            {
                return null;
            }
        }

        string GetFriendlyNameFromExe(string appName, string exePath)
        {
            try
            {
                // Try to get friendly name from version info
                var versionInfo = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(versionInfo.FileDescription))
                    return versionInfo.FileDescription;
                if (!string.IsNullOrWhiteSpace(versionInfo.ProductName))
                    return versionInfo.ProductName;
            }
            catch { }

            // Fallback to filename without extension
            return Path.GetFileNameWithoutExtension(appName);
        }

        static string CleanExePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            path = path.Trim();

            // Remove quotes
            if (path.StartsWith("\""))
            {
                var endQuote = path.IndexOf("\"", 1);
                if (endQuote > 0)
                {
                    path = path.Substring(1, endQuote - 1);
                }
            }

            // Remove parameters (anything after the exe)
            var exeIndex = path.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIndex >= 0)
            {
                path = path.Substring(0, exeIndex + 4);
            }

            return path.Trim();
        }

        void AddFallbackEditors(Dictionary<string, EditorInfo> editors)
        {

            var commonEditors = new (string Name, string Path)[]
            {
                ("Paint", @"C:\Windows\System32\mspaint.exe"),
                ("Paint.NET", @"C:\Program Files\Paint.NET\PaintDotNet.exe"),
                ("Paint.NET (x86)", @"C:\Program Files (x86)\Paint.NET\PaintDotNet.exe"),
                ("GIMP", @"C:\Program Files\GIMP 2\bin\gimp-2.10.exe"),
                ("GIMP (old)", @"C:\Program Files\GIMP 2\bin\gimp-2.8.exe"),
                ("Adobe Photoshop", @"C:\Program Files\Adobe\Adobe Photoshop 2024\Photoshop.exe"),
                ("Adobe Photoshop (2023)", @"C:\Program Files\Adobe\Adobe Photoshop 2023\Photoshop.exe"),
                ("Adobe Photoshop (2022)", @"C:\Program Files\Adobe\Adobe Photoshop 2022\Photoshop.exe"),
                ("IrfanView", @"C:\Program Files\IrfanView\i_view64.exe"),
                ("IrfanView (x86)", @"C:\Program Files (x86)\IrfanView\i_view32.exe"),
                ("XnView", @"C:\Program Files\XnView\xnview.exe"),
                ("XnView MP", @"C:\Program Files\XnViewMP\xnviewmp.exe"),
                ("PhotoScape", @"C:\Program Files\PhotoScape\PhotoScape.exe"),
                ("PhotoScape (x86)", @"C:\Program Files (x86)\PhotoScape\PhotoScape.exe"),
                ("FastStone Image Viewer", @"C:\Program Files\FastStone Image Viewer\FSViewer.exe"),
                ("FastStone Image Viewer (x86)", @"C:\Program Files (x86)\FastStone Image Viewer\FSViewer.exe"),
                ("Windows Photos (UWP)", @"C:\Program Files\WindowsApps"), // UWP - path only, will be searched
            };

            foreach (var (name, path) in commonEditors)
            {
                try
                {
                    string actualPath = path;

                    // If path is a directory (UWP apps), search for executable inside
                    if (Directory.Exists(path) && !File.Exists(path))
                    {
                        // Search for common executable names in UWP app directories
                        var exeNames = new[] { "Photos.exe" };
                        foreach (var exeName in exeNames)
                        {
                            try
                            {
                                var matches = Directory.GetFiles(path, exeName, SearchOption.AllDirectories);
                                if (matches.Length > 0)
                                {
                                    actualPath = matches[0];
                                    break;
                                }
                            }
                            catch { }
                        }

                        // If not found, try any .exe
                        if (Directory.Exists(actualPath) && !File.Exists(actualPath))
                        {
                            try
                            {
                                var matches = Directory.GetFiles(path, "*.exe", SearchOption.AllDirectories);
                                if (matches.Length > 0)
                                    actualPath = matches[0];
                            }
                            catch { }
                        }
                        
                        // If still a directory, skip
                        if (Directory.Exists(actualPath) && !File.Exists(actualPath))
                        {

                            continue;
                        }
                    }

                    if (File.Exists(actualPath))
                    {
                        var key = actualPath.ToLowerInvariant();
                        if (!editors.ContainsKey(key))
                        {
                            editors[key] = new EditorInfo
                            {
                                NomeAmigavel = name,
                                CaminhoExe = actualPath,
                                IsCustom = false
                            };

                        }
                    }
                }
                catch (Exception ex)
                {

                }
            }
        }

        class CacheData
        {
            public DateTime Timestamp { get; set; }
            public List<EditorInfo> Editors { get; set; }
        }

        CacheData LoadCache()
        {
            try
            {
                if (!File.Exists(_cachePath))
                    return null;

                var json = File.ReadAllText(_cachePath);
                return JsonConvert.DeserializeObject<CacheData>(json);
            }
            catch
            {
                return null;
            }
        }

        void SaveCache(List<EditorInfo> editors)
        {
            try
            {
                var data = new CacheData
                {
                    Timestamp = DateTime.Now,
                    Editors = editors
                };
                var json = JsonConvert.SerializeObject(data, Formatting.Indented);
                File.WriteAllText(_cachePath, json);
            }
            catch
            {
                // Ignore cache save errors
            }
        }

        public async Task AddCustomEditorAsync(EditorInfo editor)
        {
            try
            {
                var cached = LoadCache();
                var editors = cached?.Editors ?? new List<EditorInfo>();
                
                // Check if already exists
                if (!editors.Any(e => string.Equals(e.CaminhoExe, editor.CaminhoExe, StringComparison.OrdinalIgnoreCase)))
                {
                    editors.Add(editor);
                    SaveCache(editors);
                }
            }
            catch
            {
                // Ignore errors
            }
        }

        public async Task ClearCacheAsync()
        {
            try
            {
                if (File.Exists(_cachePath))
                {
                    File.Delete(_cachePath);
                }
            }
            catch
            {
                // Ignore errors
            }
        }

        #region P/Invoke

        enum AssocStr
        {
            ASSOCSTR_COMMAND = 1,
            ASSOCSTR_EXECUTABLE = 2,
            ASSOCSTR_FRIENDLYDOCNAME = 3,
            ASSOCSTR_FRIENDLYAPPNAME = 4,
            ASSOCSTR_NOOPEN = 5,
            ASSOCSTR_SHELLNEWVALUE = 6,
            ASSOCSTR_DDECOMMAND = 7,
            ASSOCSTR_DDEIFEXEC = 8,
            ASSOCSTR_DDEAPPLICATION = 9,
            ASSOCSTR_DDETOPIC = 10
        }

        [DllImport("Shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = true)]
        static extern int AssocQueryString(AssocF flags, AssocStr str, string pszAssoc, string pszExtra, [Out] StringBuilder pszOut, ref uint pcchOut);

        [Flags]
        enum AssocF
        {
            None = 0,
            INIT_NOREMAPCLSID = 0x1,
            INIT_BYEXENAME = 0x2,
            OPEN_BYEXENAME = 0x2,
            INIT_DEFAULTTOSTAR = 0x4,
            INIT_DEFAULTTOFOLDER = 0x8,
            NOUSERSETTINGS = 0x10,
            NOTRUNCATE = 0x20,
            VERIFY = 0x40,
            REMAPRUNDLL = 0x80,
            NOFIXUPS = 0x100,
            IGNOREBASECLASS = 0x200
        }

        string AssocQueryString(string extension, AssocStr str)
        {
            uint capacity = 260;
            var sb = new StringBuilder((int)capacity);
            int hr = AssocQueryString(AssocF.None, str, extension, null, sb, ref capacity);
            if (hr == 0)
                return sb.ToString();

            if (hr == -2147024774) // E_POINTER - buffer too small
            {
                sb = new StringBuilder((int)capacity);
                hr = AssocQueryString(AssocF.None, str, extension, null, sb, ref capacity);
                if (hr == 0)
                    return sb.ToString();
            }

            return null;
        }

        #endregion
    }
}
