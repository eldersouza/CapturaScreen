using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Captura.Loc;
using Captura.Models;
using Reactive.Bindings;

namespace Captura.ViewModels
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class ScreenShotsSettingsViewModel : ViewModelBase
    {
        readonly IImageEditorDetector _editorDetector;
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
                        _settings.ScreenShots.ExternalEditor = value.CaminhoExe;
                    }
                }
            }
        }

        public ICommand RefreshCommand { get; }
        public ICommand ResetCommand { get; }

        public ScreenShotsSettingsViewModel(ILocalizationProvider Loc,
            Settings Settings,
            IImageEditorDetector EditorDetector) : base(Settings, Loc)
        {
            _loc = Loc;
            _settings = Settings;
            _editorDetector = EditorDetector;

            RefreshCommand = new ReactiveCommand()
                .WithSubscribe(async () => await LoadEditorsAsync(forceRefresh: true));

            ResetCommand = new ReactiveCommand()
                .WithSubscribe(async () =>
                {
                    _settings.ScreenShots.ExternalEditor = "";
                    await _editorDetector.ClearCacheAsync();
                    await LoadEditorsAsync(forceRefresh: true);
                });

            // Load editors on startup
            _ = LoadEditorsAsync();
        }

        public async Task LoadEditorsAsync(bool forceRefresh = false)
        {
            try
            {
                var extensions = _settings.ScreenShots.GetImageExtensions().ToList();
                var editors = await _editorDetector.DetectAsync(extensions);

                AvailableEditors.Clear();
                foreach (var editor in editors)
                {
                    AvailableEditors.Add(editor);
                }

                // Add "Custom..." option at the end
                AvailableEditors.Add(new EditorInfo
                {
                    NomeAmigavel = "Custom...",
                    CaminhoExe = "",
                    IsCustom = true
                });

                // Select the current editor if it matches, otherwise select first non-custom
                var currentExe = _settings.ScreenShots.ExternalEditor;
                var match = AvailableEditors.FirstOrDefault(e => !e.IsCustom &&
                    string.Equals(e.CaminhoExe, currentExe, StringComparison.OrdinalIgnoreCase));

                if (match != null)
                {
                    SelectedEditor = match;
                }
                else if (!string.IsNullOrWhiteSpace(currentExe))
                {
                    // Current value is custom - update the "Custom..." item with saved path and select it
                    var customItem = AvailableEditors.FirstOrDefault(e => e.IsCustom);
                    if (customItem != null)
                    {
                        var name = System.IO.Path.GetFileNameWithoutExtension(currentExe);
                        customItem.NomeAmigavel = name;
                        customItem.CaminhoExe = currentExe;
                        OnPropertyChanged(nameof(AvailableEditors));
                        SelectedEditor = customItem;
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
                    string.Equals(e.CaminhoExe, customPath, StringComparison.OrdinalIgnoreCase));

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
                    
                    var newEditor = new EditorInfo
                    {
                        NomeAmigavel = name,
                        CaminhoExe = customPath,
                        IsCustom = false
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