using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Captura.Models;
using Microsoft.Win32;

namespace Captura.Windows.Services
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class UwpEditorDetector : IImageEditorDetector
    {
        // Image extensions we care about
        static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".dib", ".webp", ".avif", ".heic", ".tiff", ".tif", ".ico"
        };

        // Known image-capable UWP apps (PackageFamilyName prefixes)
        static readonly HashSet<string> KnownImageApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft.Windows.Photos",
            "Microsoft.MSPaint",
            "Microsoft.FreshPaint",
            "Microsoft.Paint3D",
            "Adobe.PhotoshopExpress",
            "Microsoft.Sketchable",
            "Autodesk.SketchBook",
            "Corel.PaintShopPro",
            "Corel.Painter",
            "Xara.Designer",
            "Inkscape",
            "Krita"
        };

        public async Task<IReadOnlyList<EditorInfo>> DetectAsync(IEnumerable<string> extensions)
        {
            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // Get all package family names that have file associations for image types
                var packageFamilyNames = GetPackagesWithImageAssociations();
                
                foreach (var packageFamilyName in packageFamilyNames)
                {
                    try
                    {
                        var appEntries = GetAppListEntries(packageFamilyName);
                        foreach (var appEntry in appEntries)
                        {
                            // Quick filter: check if it's a known image-capable UWP app
                            if (!KnownImageApps.Any(known => packageFamilyName.StartsWith(known, StringComparison.OrdinalIgnoreCase)))
                                continue;

                            var editor = CreateEditorInfo(appEntry, packageFamilyName);
                            if (editor != null)
                            {
                                var key = editor.Aumid?.ToLowerInvariant() ?? editor.FriendlyName.ToLowerInvariant();
                                if (!editors.ContainsKey(key))
                                {
                                    editors[key] = editor;
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Ignore errors for individual packages
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UwpEditorDetector] Error detecting UWP apps: {ex.Message}");
            }

            return editors.Values.OrderBy(e => e.FriendlyName).ToList();
        }

        HashSet<string> GetPackagesWithImageAssociations()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            try
            {
                // Check HKCU\Software\Classes\Extensions\ContractId\Windows.File\PackageId\
                using (var baseKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Extensions\ContractId\Windows.File\PackageId"))
                {
                    if (baseKey == null)
                        return result;

                    foreach (var packageFamilyName in baseKey.GetSubKeyNames())
                    {
                        using (var pkgKey = baseKey.OpenSubKey(packageFamilyName))
                        {
                            if (pkgKey == null)
                                continue;

                            foreach (var appId in pkgKey.GetSubKeyNames())
                            {
                                using (var appKey = pkgKey.OpenSubKey(appId))
                                {
                                    if (appKey == null)
                                        continue;

                                    // Check if this app has any image file type associations
                                    foreach (var ext in ImageExtensions)
                                    {
                                        var extKeyName = ext.TrimStart('.');
                                        using (var extKey = appKey.OpenSubKey(extKeyName))
                                        {
                                            if (extKey != null)
                                            {
                                                result.Add(packageFamilyName);
                                                break;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry errors
            }

            return result;
        }

        List<(string AppId, string DisplayName, string Aumid)> GetAppListEntries(string packageFamilyName)
        {
            var result = new List<(string, string, string)>();

            try
            {
                // Get app info from HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages\
                var repoPath = $@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages\{packageFamilyName}";
                
                using (var pkgKey = Registry.CurrentUser.OpenSubKey(repoPath))
                {
                    if (pkgKey == null)
                        return result;

                    // Look for App entries
                    foreach (var subKeyName in pkgKey.GetSubKeyNames())
                    {
                        if (!subKeyName.StartsWith("App_", StringComparison.OrdinalIgnoreCase))
                            continue;

                        using (var appKey = pkgKey.OpenSubKey(subKeyName))
                        {
                            if (appKey == null)
                                continue;

                            var appId = appKey.GetValue("AppId") as string ?? subKeyName.Replace("App_", "");
                            var displayName = appKey.GetValue("DisplayName") as string;
                            
                            // Construct AUMID: PackageFamilyName!AppId
                            var aumid = $"{packageFamilyName}!{appId}";

                            // If no display name, try to get from the AppUserModelId location
                            if (string.IsNullOrWhiteSpace(displayName))
                            {
                                displayName = GetDisplayNameFromAumid(aumid);
                            }

                            // Fallback: use package family name
                            if (string.IsNullOrWhiteSpace(displayName))
                            {
                                displayName = packageFamilyName;
                            }

                            result.Add((appId, displayName, aumid));
                        }
                    }
                }

                // If no apps found in repository, try the AppUserModelId location
                if (result.Count == 0)
                {
                    result.AddRange(GetAppsFromAppUserModelId(packageFamilyName));
                }
            }
            catch
            {
                // Ignore
            }

            return result;
        }

        List<(string AppId, string DisplayName, string Aumid)> GetAppsFromAppUserModelId(string packageFamilyName)
        {
            var result = new List<(string, string, string)>();

            try
            {
                // Check HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\
                var sysAppDataPath = $@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\{packageFamilyName}";
                
                using (var pkgKey = Registry.CurrentUser.OpenSubKey(sysAppDataPath))
                {
                    if (pkgKey != null)
                    {
                        foreach (var subKeyName in pkgKey.GetSubKeyNames())
                        {
                            if (subKeyName.EndsWith("_"))
                            {
                                var appId = subKeyName.TrimEnd('_');
                                var aumid = $"{packageFamilyName}!{appId}";
                                var displayName = GetDisplayNameFromAumid(aumid) ?? packageFamilyName;
                                result.Add((appId, displayName, aumid));
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore
            }

            return result;
        }

        string GetDisplayNameFromAumid(string aumid)
        {
            try
            {
                // Try to get display name from HKCR\AppUserModelId\<AUMID>
                using (var key = Registry.ClassesRoot.OpenSubKey($@"AppUserModelId\{aumid}"))
                {
                    if (key != null)
                    {
                        var displayName = key.GetValue("DisplayName") as string;
                        if (!string.IsNullOrWhiteSpace(displayName))
                            return displayName;
                    }
                }

                // Try HKCU\Software\Classes\AppUserModelId\<AUMID>
                using (var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\AppUserModelId\{aumid}"))
                {
                    if (key != null)
                    {
                        var displayName = key.GetValue("DisplayName") as string;
                        if (!string.IsNullOrWhiteSpace(displayName))
                            return displayName;
                    }
                }
            }
            catch
            {
                // Ignore
            }

            return null;
        }

        EditorInfo CreateEditorInfo((string AppId, string DisplayName, string Aumid) appEntry, string packageFamilyName)
        {
            try
            {
                var name = appEntry.DisplayName;
                var aumid = appEntry.Aumid;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(aumid))
                    return null;

                return new EditorInfo
                {
                    FriendlyName = name,
                    ExePath = null, // UWP apps don't have exe paths
                    IsCustom = false,
                    IsUwp = true,
                    Aumid = aumid,
                    PackageFamilyName = packageFamilyName
                };
            }
            catch
            {
                return null;
            }
        }

        public Task AddCustomEditorAsync(EditorInfo editor)
        {
            // UWP detector doesn't handle custom editors (handled by Win32 detector)
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<EditorInfo>> LoadFromCacheAsync()
        {
            // UWP editors are cached in the unified Win32EditorDetector cache
            return Task.FromResult<IReadOnlyList<EditorInfo>>(new List<EditorInfo>());
        }

        public Task ClearCacheAsync()
        {
            // UWP detector doesn't maintain separate cache (unified cache in Win32EditorDetector)
            return Task.CompletedTask;
        }
    }
}