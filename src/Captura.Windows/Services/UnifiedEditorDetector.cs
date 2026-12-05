using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Captura.Models;

namespace Captura.Windows.Services
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class UnifiedEditorDetector : IImageEditorDetector
    {
        readonly Win32EditorDetector _win32Detector;
        readonly UwpEditorDetector _uwpDetector;

        public UnifiedEditorDetector()
        {
            _win32Detector = new Win32EditorDetector();
            _uwpDetector = new UwpEditorDetector();
        }

        public async Task<IReadOnlyList<EditorInfo>> DetectAsync(IEnumerable<string> extensions)
        {
            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase);

            // Get Win32 editors
            var win32Editors = await _win32Detector.DetectAsync(extensions);
            foreach (var editor in win32Editors)
            {
                var key = editor.ExePath?.ToLowerInvariant() ?? editor.FriendlyName.ToLowerInvariant();
                if (!editors.ContainsKey(key))
                {
                    editors[key] = editor;
                }
            }

            // Get UWP editors
            var uwpEditors = await _uwpDetector.DetectAsync(extensions);
            foreach (var editor in uwpEditors)
            {
                var key = editor.Aumid?.ToLowerInvariant() ?? editor.FriendlyName.ToLowerInvariant();
                // Don't add if same name already exists from Win32 (prefer Win32 for same app)
                if (!editors.ContainsKey(key))
                {
                    // Also check by name to avoid duplicates like "Photos" from both
                    var existingByName = editors.Values.FirstOrDefault(e => 
                        string.Equals(e.FriendlyName, editor.FriendlyName, StringComparison.OrdinalIgnoreCase));
                    if (existingByName == null)
                    {
                        editors[key] = editor;
                    }
                }
            }

            return editors.Values.OrderBy(e => e.FriendlyName).ToList();
        }

        public async Task AddCustomEditorAsync(EditorInfo editor)
        {
            await _win32Detector.AddCustomEditorAsync(editor);
        }

        public async Task<IReadOnlyList<EditorInfo>> LoadFromCacheAsync()
        {
            var editors = new Dictionary<string, EditorInfo>(StringComparer.OrdinalIgnoreCase);

            // Load Win32 editors from cache
            var win32Editors = await _win32Detector.LoadFromCacheAsync();
            foreach (var editor in win32Editors)
            {
                var key = editor.ExePath?.ToLowerInvariant() ?? editor.FriendlyName.ToLowerInvariant();
                if (!editors.ContainsKey(key))
                {
                    editors[key] = editor;
                }
            }

            // Load UWP editors from cache
            var uwpEditors = await _uwpDetector.LoadFromCacheAsync();
            foreach (var editor in uwpEditors)
            {
                var key = editor.Aumid?.ToLowerInvariant() ?? editor.FriendlyName.ToLowerInvariant();
                // Don't add if same name already exists from Win32 (prefer Win32 for same app)
                if (!editors.ContainsKey(key))
                {
                    var existingByName = editors.Values.FirstOrDefault(e => 
                        string.Equals(e.FriendlyName, editor.FriendlyName, StringComparison.OrdinalIgnoreCase));
                    if (existingByName == null)
                    {
                        editors[key] = editor;
                    }
                }
            }

            return editors.Values.OrderBy(e => e.FriendlyName).ToList();
        }

        public async Task ClearCacheAsync()
        {
            await _win32Detector.ClearCacheAsync();
        }
    }
}