using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Captura.Loc;
using Captura.Models;
using Captura.Windows.Services;
using Reactive.Bindings;

namespace Captura.ViewModels
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class ScreenShotsSettingsViewModel : ViewModelBase
    {
        readonly IImageEditorDetector _editorDetector;
        readonly IIconExtractor _iconExtractor;
        readonly Settings _settings;
        readonly ILocalizationProvider _loc;

        public ObservableCollection<EditorInfo> AvailableEditors { get; } = new ObservableCollection<EditorInfo>();

        EditorInfo _selectedEditor;

        public EditorInfo SelectedEditor
        {
            get => _selectedEditor;
            set
            {
                if (Set(ref _selectedEditor, value))
                {
                    if (value != null && !value.IsCustom)
                    {
                        // For UWP editors, store AUMID; for Win32, store exe path
                        _settings.ScreenShots.ExternalEditor = value.IsUwp ? value.Aumid : value.ExePath;
                    }
                }
            }
        }

        public ICommand RefreshCommand { get; }
        public ICommand ResetCommand { get; }

        public ScreenShotsSettingsViewModel(ILocalizationProvider Loc,
            Settings Settings,
            IImageEditorDetector EditorDetector,
            IIconExtractor IconExtractor) : base(Settings, Loc)
        {
            _loc = Loc;
            _settings = Settings;
            _editorDetector = EditorDetector;
            _iconExtractor = IconExtractor;

            RefreshCommand = new ReactiveCommand()
                .WithSubscribe(async () => await LoadEditorsAsync(forceRefresh: true));

            ResetCommand = new ReactiveCommand()
                .WithSubscribe(async () =>
                {
                    _settings.ScreenShots.ExternalEditor = "";
                    await _editorDetector.ClearCacheAsync();
                    await LoadEditorsAsync(forceRefresh: true);
                });

            // Load from cache on startup (if valid), or run detection if cache is empty
            _ = LoadEditorsAsync(forceRefresh: false, cacheOnly: true);
        }

        public async Task LoadEditorsAsync(bool forceRefresh = false, bool cacheOnly = false)
        {
            try
            {
                List<EditorInfo> editors;

                if (cacheOnly)
                {
                    // Only load from cache
                    editors = (await _editorDetector.LoadFromCacheAsync()).ToList();
                    
                    // If cache is empty, run detection (same as Refresh button)
                    if (!editors.Any())
                    {
                        var extensions = _settings.ScreenShots.GetImageExtensions().ToList();
                        editors = (await _editorDetector.DetectAsync(extensions)).ToList();
                    }
                }
                else
                {
                    // Normal mode: run detection (cache used if valid)
                    var extensions = _settings.ScreenShots.GetImageExtensions().ToList();
                    editors = (await _editorDetector.DetectAsync(extensions)).ToList();
                }

                AvailableEditors.Clear();
                foreach (var editor in editors)
                {
                    // Extract icon for the editor
                    var icon = await _iconExtractor.ExtractIconAsync(editor, 16);
                    editor.Icon = icon;
                    AvailableEditors.Add(editor);
                }

                // Add "Custom..." option at the end (with default icon)
                AvailableEditors.Add(new EditorInfo
                {
                    FriendlyName = "Custom...",
                    ExePath = "",
                    IsCustom = true
                });

                // Select the current editor if it matches, otherwise select first non-custom
                var currentValue = _settings.ScreenShots.ExternalEditor;
                EditorInfo match = null;

                if (!string.IsNullOrWhiteSpace(currentValue))
                {
                    // Try to match by exe path (Win32) or AUMID (UWP)
                    match = AvailableEditors.FirstOrDefault(e => !e.IsCustom &&
                        (e.IsUwp 
                            ? string.Equals(e.Aumid, currentValue, StringComparison.OrdinalIgnoreCase)
                            : string.Equals(e.ExePath, currentValue, StringComparison.OrdinalIgnoreCase)));
                }

                if (match != null)
                {
                    SelectedEditor = match;
                }
                else if (!string.IsNullOrWhiteSpace(currentValue))
                {
                    // Current value not in list - select first detected editor as fallback
                    var firstEditor = AvailableEditors.FirstOrDefault(e => !e.IsCustom);
                    if (firstEditor != null)
                    {
                        SelectedEditor = firstEditor;
                    }
                }
                else
                {
                    SelectedEditor = AvailableEditors.FirstOrDefault(e => !e.IsCustom);
                }
            }
            catch
            {
                // Ignore errors, keep existing editors
            }
        }

        public void OnCustomSelected(string customPath)
        {
            if (!string.IsNullOrWhiteSpace(customPath))
            {
                _settings.ScreenShots.ExternalEditor = customPath;

                var name = System.IO.Path.GetFileNameWithoutExtension(customPath);

                // Check if this custom editor is already in the list (not the "Custom..." item)
                var existingCustom = AvailableEditors.FirstOrDefault(e => !e.IsCustom &&
                    string.Equals(e.ExePath, customPath, StringComparison.OrdinalIgnoreCase));

                if (existingCustom != null)
                {
                    // Already in list, just select it
                    SelectedEditor = existingCustom;
                }
                else
                {
                    // Add as new regular item before "Custom..."
                    var customItem = AvailableEditors.FirstOrDefault(e => e.IsCustom);
                    var insertIndex = customItem != null ? AvailableEditors.IndexOf(customItem) : AvailableEditors.Count;
                    
                    // Extract icon for the new editor
                    var icon = _iconExtractor.ExtractIcon(customPath, 16);
                    
                    var newEditor = new EditorInfo
                    {
                        FriendlyName = name,
                        ExePath = customPath,
                        IsCustom = false,
                        Icon = icon
                    };
                    
                    AvailableEditors.Insert(insertIndex, newEditor);
                    
                    // Save to cache so it persists
                    _ = _editorDetector.AddCustomEditorAsync(newEditor);
                    
                    SelectedEditor = newEditor;
                }
            }
        }
    }
}