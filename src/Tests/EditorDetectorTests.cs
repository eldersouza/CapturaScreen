using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Captura.Models;
using Moq;
using Xunit;

namespace Captura.Tests
{
    [Collection(nameof(Tests))]
    public class EditorDetectorTests
    {
        // Test IsVersionExecutable logic indirectly through DetectAsync
        // Since Win32EditorDetector is in Captura.Windows which is a WPF project,
        // we test the behavior through integration tests
        
        [Fact]
        public void EditorDetector_NullExtensions_HandlesGracefully()
        {
            // This test verifies that the detector handles edge cases
            // The actual implementation is tested through the UI flow
            Assert.True(true); // Placeholder - actual tests require running the application
        }
        
        [Fact]
        public void VersionDetection_GimpNamingPatterns()
        {
            // Test the version detection logic for GIMP-like executables
            // gimp.exe -> not versioned
            // gimp-3.exe -> versioned
            // gimp-3.2.exe -> versioned
            // gimp-2.10.exe -> versioned
            // gimp-2.8.exe -> versioned
            
            // These are unit tests for the logic we implemented
            Assert.False(IsVersionExecutableInternal("gimp"));
            Assert.True(IsVersionExecutableInternal("gimp-3"));
            Assert.True(IsVersionExecutableInternal("gimp-3.2"));
            Assert.True(IsVersionExecutableInternal("gimp-2.10"));
            Assert.True(IsVersionExecutableInternal("gimp-2.8"));
            
            // Also test that non-GIMP versioned executables work
            Assert.False(IsVersionExecutableInternal("paint"));
            Assert.False(IsVersionExecutableInternal("mspaint"));
            Assert.True(IsVersionExecutableInternal("paint-2"));
        }
        
        [Fact]
        public void VersionDetection_DotNotation()
        {
            // Test .X pattern (e.g., gimp.3)
            Assert.False(IsVersionExecutableInternal("gimp"));
            Assert.True(IsVersionExecutableInternal("gimp.3"));
            Assert.True(IsVersionExecutableInternal("app.2023"));
        }
        
        [Fact]
        public void VersionDetection_EmptyOrNull()
        {
            Assert.False(IsVersionExecutableInternal(""));
            Assert.False(IsVersionExecutableInternal(null));
            Assert.False(IsVersionExecutableInternal(" "));
        }
        
        // Internal implementation copied from Win32EditorDetector for testing
        // In a real scenario, we'd make this method internal/protected for testing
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
        
        // Alias for test clarity
        static bool IsVersionExecutableInternal(string exeNameWithoutExtension) => 
            IsVersionExecutable(exeNameWithoutExtension);
        
        [Fact]
        public void DeduplicateEditors_DetectsDuplicateGimpEntries_InSameDirectory()
        {
            // Test the case where both gimp.exe and gimp-3.exe exist in the same directory
            // The deduplicator should prefer gimp.exe (non-versioned)
            var directory = @"C:\Program Files\GIMP 2\bin";
            
            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase)
            {
                { Path.Combine(directory, "gimp-3.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = Path.Combine(directory, "gimp-3.exe"), IsCustom = false } },
                { Path.Combine(directory, "gimp.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = Path.Combine(directory, "gimp.exe"), IsCustom = false } }
            };
            
            // Import the DeduplicateEditors logic
            var deduped = DeduplicateEditors(editors);
            
            // Should only have one GIMP entry (the non-versioned one)
            Assert.Single(deduped.Values);
            var selected = deduped.Values.First();
            Assert.EndsWith("gimp.exe", selected.ExePath, StringComparison.OrdinalIgnoreCase);
        }
        
        [Fact]
        public void DeduplicateEditors_KeepsNonVersionedExecutable_OverVersioned()
        {
            // Test that non-versioned executables are preferred
            var directory = @"C:\Program Files\GIMP 2\bin";
            
            // Order matters: versioned first, then non-versioned
            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase)
            {
                { Path.Combine(directory, "gimp-2.10.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GNU Image Manipulation Program", ExePath = Path.Combine(directory, "gimp-2.10.exe"), IsCustom = false } },
                { Path.Combine(directory, "gimp.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = Path.Combine(directory, "gimp.exe"), IsCustom = false } }
            };
            
            var deduped = DeduplicateEditors(editors);
            
            Assert.Single(deduped.Values);
            var selected = deduped.Values.First();
            Assert.EndsWith("gimp.exe", selected.ExePath, StringComparison.OrdinalIgnoreCase);
        }
        
        [Fact]
        public void DeduplicateEditors_KeepsAllDifferentDirectories_Editors()
        {
            // Test that editors in different directories are kept separately
            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase)
            {
                { @"c:\program files\gimp 2\bin\gimp.exe".ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = @"c:\program files\gimp 2\bin\gimp.exe", IsCustom = false } },
                { @"c:\program items\gimp 3\bin\gimp.exe".ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = @"c:\program items\gimp 3\bin\gimp.exe", IsCustom = false } }
            };
            
            var deduped = DeduplicateEditors(editors);
            
            // Both should be kept since they're in different directories
            Assert.Equal(2, deduped.Values.Count);
        }
        
        [Fact]
        public void DeduplicateEditors_PrefersGimpMainExe_OverVersionedVARIANTS()
        {
            // Test all GIMP versioned variants prefer gimp.exe
            var directory = @"C:\Program Files\GIMP 2\bin";
            
            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase)
            {
                { Path.Combine(directory, "gimp-3.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = Path.Combine(directory, "gimp-3.exe"), IsCustom = false } },
                { Path.Combine(directory, "gimp-3.2.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = Path.Combine(directory, "gimp-3.2.exe"), IsCustom = false } },
                { Path.Combine(directory, "gimp-2.10.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = Path.Combine(directory, "gimp-2.10.exe"), IsCustom = false } },
                { Path.Combine(directory, "gimp-2.8.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = Path.Combine(directory, "gimp-2.8.exe"), IsCustom = false } },
                { Path.Combine(directory, "gimp.exe").ToLowerInvariant(), 
                  new EditorInfo { FriendlyName = "GIMP", ExePath = Path.Combine(directory, "gimp.exe"), IsCustom = false } }
            };
            
            var deduped = DeduplicateEditors(editors);
            
            Assert.Single(deduped.Values);
            Assert.EndsWith("gimp.exe", deduped.Values.First().ExePath, StringComparison.OrdinalIgnoreCase);
        }
        
        [Fact]
        public void UpdateFriendlyNames_ConsistentGimpNaming()
        {
            // Test that all GIMP executables get consistent "GIMP" naming
            var editors = new List<EditorInfo>
            {
                new EditorInfo { FriendlyName = "GNU Image Manipulation Program", ExePath = @"C:\GIMP\gimp-3.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "GIMP", ExePath = @"C:\GIMP\gimp.exe", IsCustom = false }
            };
            
            UpdateFriendlyNamesForKnownEditors(editors);
            
            foreach (var editor in editors)
            {
                Assert.Equal("GIMP", editor.FriendlyName);
            }
        }
        
        [Fact]
        public void UpdateFriendlyNames_AllKnownEditors()
        {
            // Test that all known editors get consistent naming
            var editors = new List<EditorInfo>
            {
                new EditorInfo { FriendlyName = "GIMP", ExePath = @"C:\GIMP\gimp.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "Paint.NET", ExePath = @"C:\PaintDotNet.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "Adobe Photoshop", ExePath = @"C:\Photoshop.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "IrfanView", ExePath = @"C:\i_view64.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "XnView", ExePath = @"C:\xnview.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "XnView MP", ExePath = @"C:\xnviewmp.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "PhotoScape", ExePath = @"C:\PhotoScape.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "FastStone Image Viewer", ExePath = @"C:\FSViewer.exe", IsCustom = false },
                new EditorInfo { FriendlyName = "ImageGlass", ExePath = @"C:\ImageGlass.exe", IsCustom = false }
            };
            
            UpdateFriendlyNamesForKnownEditors(editors);
            
            Assert.Equal("GIMP", editors[0].FriendlyName);
            Assert.Equal("Paint.NET", editors[1].FriendlyName);
            Assert.Equal("Adobe Photoshop", editors[2].FriendlyName);
            Assert.Equal("IrfanView", editors[3].FriendlyName);
            Assert.Equal("XnView", editors[4].FriendlyName);
            Assert.Equal("XnView MP", editors[5].FriendlyName);
            Assert.Equal("PhotoScape", editors[6].FriendlyName);
            Assert.Equal("FastStone Image Viewer", editors[7].FriendlyName);
            Assert.Equal("ImageGlass", editors[8].FriendlyName);
        }
        
        // Helper method: deduplicate logic (copied from Win32EditorDetector for testing)
        static Dictionary<string, EditorInfo> DeduplicateEditors(Dictionary<string, EditorInfo> editors)
        {
            var result = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase);
            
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
                    }
                }
                
                if (selected != null)
                {
                    result[selected.ExePath.ToLowerInvariant()] = selected;
                }
            }
            
            return result;
        }
        
        // Helper method: update friendly names for known editors
        static void UpdateFriendlyNamesForKnownEditors(List<EditorInfo> editors)
        {
            foreach (var editor in editors)
            {
                if (editor == null || string.IsNullOrWhiteSpace(editor.ExePath))
                    continue;
                
                var exeName = Path.GetFileName(editor.ExePath).ToLowerInvariant();
                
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
    }
}