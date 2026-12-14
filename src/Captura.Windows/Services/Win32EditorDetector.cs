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
            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase);

            if (cached != null && (DateTime.Now - cached.Timestamp).TotalHours < 24)
            {
                // Load cached editors
                foreach (var editor in cached.Editors)
                {
                    if (string.IsNullOrWhiteSpace(editor.ExePath))
                        continue;
                    
                    var key = editor.ExePath.ToLowerInvariant();
                    if (!editors.ContainsKey(key))
                    {
                        editors[key] = editor;
                    }
                }
            }
            else
            {
                // No valid cache - run full detection
                var extList = extensions.ToList();

                foreach (var ext in extList)
                {
                    // 1. System default via AssocQueryString
                    AddSystemDefault(ext, editors);

                    // 2. User's "Open With" list (MRU)
                    AddOpenWithList(ext, editors);
                }
            }

            // Fallback: ALWAYS check common editor locations to supplement (even from cache)
            // AddCustomPathEditors allows multiple executables from same directory
            AddFallbackEditors(editors);

            // Deduplicate: prefer non-versioned executables in the same directory
            var deduped = DeduplicateEditors(editors);

            var result = deduped.Values.ToList();
            
            // Update FriendlyNames for known editors in case cache has different names
            // e.g., "GNU Image Manipulation Program" -> "GIMP"
            UpdateFriendlyNamesForKnownEditors(result);

            result = result.OrderBy(e => e.FriendlyName).ToList();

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
                        FriendlyName = friendlyName,
                        ExePath = exePath,
                        IsCustom = false
                    };
                }
            }
            catch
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
                            FriendlyName = friendlyName,
                            ExePath = exePath,
                            IsCustom = false
                        };
                    }
                }
            }
            catch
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
            catch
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

        Dictionary<string, EditorInfo> DeduplicateEditors(Dictionary<string, EditorInfo> editors)
        {
            var result = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase);
            
            // Group by directory
            var byDirectory = editors.Values
                .Where(e => e != null)
                .GroupBy(e => Path.GetDirectoryName(e.ExePath)?.ToLowerInvariant() ?? "")
                .ToList();
            
            foreach (var group in byDirectory)
            {
                EditorInfo selected = null;
                
                foreach (var editor in group)
                {
                    if (selected == null)
                    {
                        selected = editor;
                    }
                    else
                    {
                        // Compare executable names: prefer non-versioned over versioned
                        var selectedName = Path.GetFileNameWithoutExtension(selected.ExePath).ToLowerInvariant();
                        var editorName = Path.GetFileNameWithoutExtension(editor.ExePath).ToLowerInvariant();
                        
                        var selectedIsVersion = IsVersionExecutable(selectedName);
                        var editorIsVersion = IsVersionExecutable(editorName);
                        
                        // Prefer non-versioned executable
                        if (!selectedIsVersion && editorIsVersion)
                        {
                            // Keep existing (non-versioned is always preferred)
                        }
                        else if (!editorIsVersion && selectedIsVersion)
                        {
                            // Replace with non-versioned
                            selected = editor;
                        }
                        // else: both versioned or both non-versioned - keep first one
                    }
                }
                
                if (selected != null)
                {
                    result[selected.ExePath.ToLowerInvariant()] = selected;
                }
            }
            
            return result;
        }

        void AddFallbackEditors(Dictionary<string, EditorInfo> editors)
        {
            // Known editor executable names to search in PATH and common locations
            // Order matters: prefer "main" exe (no version suffix) first
            var editorExeNames = new (string FriendlyName, string[] ExeNames)[]
            {
                ("Paint", new[] { "mspaint.exe" }),
                ("Paint.NET", new[] { "PaintDotNet.exe" }),
                // GIMP: prefer gimp.exe (main), then versioned ones
                ("GIMP", new[] { "gimp.exe", "gimp-3.exe", "gimp-3.2.exe", "gimp-2.10.exe", "gimp-2.8.exe" }),
                ("Adobe Photoshop", new[] { "Photoshop.exe" }),
                ("IrfanView", new[] { "i_view64.exe", "i_view32.exe" }),
                ("XnView", new[] { "xnview.exe" }),
                ("XnView MP", new[] { "xnviewmp.exe" }),
                ("PhotoScape", new[] { "PhotoScape.exe" }),
                ("FastStone Image Viewer", new[] { "FSViewer.exe" }),
                ("ImageGlass", new[] { "ImageGlass.exe" }),
            };

            // Search paths: PATH env + common program folders + WindowsApps
            var searchPaths = new List<string>();

            // PATH environment variable
            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                searchPaths.AddRange(pathEnv.Split(';').Where(p => !string.IsNullOrWhiteSpace(p)));
            }

            // Common program locations
            searchPaths.AddRange(new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                // WindowsApps execution aliases (modern mspaint, etc.)
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps"),
                // GIMP 3 common location
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\GIMP 3\bin"),
            });

            // Also check specific known locations for each editor
            var specificPaths = new (string FriendlyName, string[] Paths)[]
            {
                ("Paint", new[] 
                { 
                    @"C:\Windows\System32\mspaint.exe",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\mspaint.exe")
                }),
                ("Paint.NET", new[] 
                { 
                    @"C:\Program Files\Paint.NET\PaintDotNet.exe",
                    @"C:\Program Files (x86)\Paint.NET\PaintDotNet.exe"
                }),
                ("GIMP", new[] 
                { 
                    // GIMP 3 (modern, per-user install) - prefer main exe first
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\GIMP 3\bin\gimp.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\GIMP 3\bin\gimp-3.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\GIMP 3\bin\gimp-3.2.exe"),
                    // GIMP 2 (traditional)
                    @"C:\Program Files\GIMP 2\bin\gimp-2.10.exe",
                    @"C:\Program Files\GIMP 2\bin\gimp-2.8.exe",
                    @"C:\Program Files (x86)\GIMP 2\bin\gimp-2.10.exe",
                    @"C:\Program Files (x86)\GIMP 2\bin\gimp-2.8.exe",
                }),
                ("Adobe Photoshop", new[] 
                { 
                    @"C:\Program Files\Adobe\Adobe Photoshop 2024\Photoshop.exe",
                    @"C:\Program Files\Adobe\Adobe Photoshop 2023\Photoshop.exe",
                    @"C:\Program Files\Adobe\Adobe Photoshop 2022\Photoshop.exe"
                }),
                ("IrfanView", new[] 
                { 
                    @"C:\Program Files\IrfanView\i_view64.exe",
                    @"C:\Program Files (x86)\IrfanView\i_view32.exe"
                }),
                ("XnView", new[] { @"C:\Program Files\XnView\xnview.exe" }),
                ("XnView MP", new[] { @"C:\Program Files\XnViewMP\xnviewmp.exe" }),
                ("PhotoScape", new[] 
                { 
                    @"C:\Program Files\PhotoScape\PhotoScape.exe",
                    @"C:\Program Files (x86)\PhotoScape\PhotoScape.exe"
                }),
                ("FastStone Image Viewer", new[] 
                { 
                    @"C:\Program Files\FastStone Image Viewer\FSViewer.exe",
                    @"C:\Program Files (x86)\FastStone Image Viewer\FSViewer.exe"
                }),
                ("ImageGlass", new[] 
                { 
                    @"C:\Program Files\ImageGlass\ImageGlass.exe",
                    @"C:\Program Files (x86)\ImageGlass\ImageGlass.exe"
                }),
            };

            var allCheckedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Check specific paths first (these have preferred friendly names)
            foreach (var (friendlyName, paths) in specificPaths)
            {
                foreach (var path in paths)
                {
                    if (string.IsNullOrWhiteSpace(path) || allCheckedPaths.Contains(path))
                        continue;
                    allCheckedPaths.Add(path);

                    try
                    {
                        if (File.Exists(path))
                        {
                            var key = path.ToLowerInvariant();
                            
                            if (!editors.ContainsKey(key))
                            {
                                editors[key] = new EditorInfo
                                {
                                    FriendlyName = friendlyName,
                                    ExePath = path,
                                    IsCustom = false
                                };
                            }
                        }
                    }
                    catch { }
                }
            }

            // Then search for exe names in PATH and common folders
            foreach (var (friendlyName, exeNames) in editorExeNames)
            {
                foreach (var exeName in exeNames)
                {
                    foreach (var basePath in searchPaths)
                    {
                        try
                        {
                            if (string.IsNullOrWhiteSpace(basePath) || !Directory.Exists(basePath))
                                continue;

                            var fullPath = Path.Combine(basePath, exeName);
                            if (allCheckedPaths.Contains(fullPath))
                                continue;
                            allCheckedPaths.Add(fullPath);

                            if (File.Exists(fullPath))
                            {
                                var key = fullPath.ToLowerInvariant();

                                if (!editors.ContainsKey(key))
                                {
                                    // Always use the known friendly name for specific paths (e.g., "GIMP" not "GNU Image Manipulation Program")
                                    // This ensures consistent deduplication by keeping FriendlyName consistent for versioned executables
                                    editors[key] = new EditorInfo
                                    {
                                        FriendlyName = friendlyName,
                                        ExePath = fullPath,
                                        IsCustom = false
                                    };
                                }
                                break; // Found this exe in this basePath, no need to search other paths for this exeName
                            }
                        }
                        catch { }
                    }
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
                var cacheEditors = editors
                    .Where(e => e != null)
                    .Select(e => new EditorInfo
                    {
                        FriendlyName = e.FriendlyName,
                        ExePath = e.ExePath,
                        IsCustom = e.IsCustom,
                        IsUwp = e.IsUwp,
                        Aumid = e.Aumid,
                        PackageFamilyName = e.PackageFamilyName
                    })
                    .ToList();

                var data = new CacheData
                {
                    Timestamp = DateTime.Now,
                    Editors = cacheEditors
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
            if (editor == null)
                return;

            try
            {
                var cached = LoadCache();
                var editors = cached?.Editors ?? new List<EditorInfo>();
                
                // Check if already exists
                if (!editors.Any(e => string.Equals(e.ExePath, editor.ExePath, StringComparison.OrdinalIgnoreCase)))
                {
                    // Create a clean copy without Icon (BitmapImage is not JSON serializable)
                    // without mutating the caller's EditorInfo instance used by the UI.
                    editors.Add(new EditorInfo
                    {
                        FriendlyName = editor.FriendlyName,
                        ExePath = editor.ExePath,
                        IsCustom = editor.IsCustom,
                        IsUwp = editor.IsUwp,
                        Aumid = editor.Aumid,
                        PackageFamilyName = editor.PackageFamilyName
                    });
                    SaveCache(editors);
                }
            }
            catch
            {
                // Ignore errors
            }
        }

        public async Task<IReadOnlyList<EditorInfo>> LoadFromCacheAsync()
        {
            try
            {
                var cached = LoadCache();
                if (cached != null && (DateTime.Now - cached.Timestamp).TotalHours < 24)
                {
                    // Build dictionary from cached editors (by full path key)
                    var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase);
                    
                    foreach (var editor in cached.Editors)
                    {
                        if (string.IsNullOrWhiteSpace(editor.ExePath))
                            continue;
                        
                        var key = editor.ExePath.ToLowerInvariant();
                        if (!editors.ContainsKey(key))
                        {
                            editors[key] = editor;
                        }
                    }
                    
                    // Fallback: ALWAYS check common editor locations to supplement cache
                    // This ensures versioned executables are replaced with non-versioned ones
                    // and FriendlyNames are kept consistent for known editors
                    AddFallbackEditors(editors);
                    
                    // Deduplicate: prefer non-versioned executables in the same directory
                    var deduped = DeduplicateEditors(editors);
                    
                    // Update FriendlyNames for known editors in case cache has different names
                    // e.g., "GNU Image Manipulation Program" -> "GIMP"
                    var result = deduped.Values.ToList();
                    UpdateFriendlyNamesForKnownEditors(result);
                    
                    return result.OrderBy(e => e.FriendlyName).ToList();
                }
            }
            catch
            {
                // Ignore errors
            }
            return new List<EditorInfo>();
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
        
        /// <summary>
        /// Updates FriendlyNames for known editors to ensure consistency.
        /// E.g., "GNU Image Manipulation Program" -> "GIMP" for GIMP executables.
        /// </summary>
        void UpdateFriendlyNamesForKnownEditors(List<EditorInfo> editors)
        {
            foreach (var editor in editors)
            {
                if (editor == null || string.IsNullOrWhiteSpace(editor.ExePath))
                    continue;
                
                var exeName = Path.GetFileName(editor.ExePath).ToLowerInvariant();
                
                // Update known editors with their standard friendly names
                if (exeName.Contains("gimp"))
                {
                    editor.FriendlyName = "GIMP";
                }
                else if (exeName.Contains("paintdotnet"))
                {
                    editor.FriendlyName = "Paint.NET";
                }
                else if (exeName.Contains("photoshop"))
                {
                    editor.FriendlyName = "Adobe Photoshop";
                }
                else if (exeName.Contains("i_view"))
                {
                    editor.FriendlyName = "IrfanView";
                }
                else if (exeName.Contains("xnviewmp"))
                {
                    editor.FriendlyName = "XnView MP";
                }
                else if (exeName.Contains("xnview") && !exeName.Contains("xnviewmp"))
                {
                    editor.FriendlyName = "XnView";
                }
                else if (exeName.Contains("photoscape"))
                {
                    editor.FriendlyName = "PhotoScape";
                }
                else if (exeName.Contains("fsviewer"))
                {
                    editor.FriendlyName = "FastStone Image Viewer";
                }
                else if (exeName.Contains("imageglass"))
                {
                    editor.FriendlyName = "ImageGlass";
                }
            }
        }

        /// <summary>
        /// Determines if an executable name represents a versioned variant.
        /// E.g., "gimp-3" or "gimp-2.10" is versioned, "gimp" is not.
        /// </summary>
        static bool IsVersionExecutable(string exeNameWithoutExtension)
        {
            if (string.IsNullOrWhiteSpace(exeNameWithoutExtension))
                return false;

            exeNameWithoutExtension = exeNameWithoutExtension.ToLowerInvariant();
            
            // Check for version pattern: ends with .X or contains -X or -X.X
            // e.g., "gimp-3", "gimp-2.10", "gimp-3.2"
            var parts = exeNameWithoutExtension.Split('-');
            if (parts.Length > 1)
            {
                var versionPart = parts[parts.Length - 1]; // Last part after hyphen
                // Check if it looks like a version number
                return versionPart.All(c => char.IsDigit(c) || c == '.');
            }

            // Also check for .X suffix (e.g., "gimp.3")
            if (exeNameWithoutExtension.Any(c => c == '.'))
            {
                var numericParts = exeNameWithoutExtension.Split('.')
                    .Where(p => p.All(char.IsDigit))
                    .ToArray();
                return numericParts.Length > 0;
            }

            return false;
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