using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Captura.Models;
using Captura.ViewModels;

namespace Captura
{
    public partial class ScreenShotsPage
    {
        bool _selectionChanging;
        
        // Instance variables to track if hint was shown since last user interaction
        bool _webpHintShown;
        bool _avifHintShown;
        
        // Flag to track if page has finished initial binding sync
        bool _isBindingSynced;

        public ScreenShotsPage()
        {
            InitializeComponent();
        }

        // Reset flags when page is loaded - handles navigation scenarios
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            // Reset flags when page loads
            _webpHintShown = false;
            _avifHintShown = false;
            // Mark as not synced yet - the first SelectionChanged will be from binding
            _isBindingSynced = false;
        }

        void ImageFormatComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Ignore the first SelectionChanged (it's from binding sync, not user interaction)
            if (_isBindingSynced)
            {
                if (sender is ComboBox comboBox && comboBox.SelectedValue is ImageFormats format)
                {
                    if (format == ImageFormats.Webp && !_webpHintShown)
                    {
                        _webpHintShown = true;
                        MessageBox.Show(
                            "Some image editing programs may not correctly recognize this format",
                            "Format Hint",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                    else if (format == ImageFormats.Avif && !_avifHintShown)
                    {
                        _avifHintShown = true;
                        MessageBox.Show(
                            "Some image editing programs may not correctly recognize this format",
                            "Format Hint",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                }
            }
            else
            {
                // Mark as synced after the first event
                _isBindingSynced = true;
            }
        }

        void EditorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Prevent re-entry
            if (_selectionChanging)
                return;

            var vm = EditorComboBox.DataContext as ScreenShotsSettingsViewModel;
            if (vm == null)
                return;
            var editor = EditorComboBox.SelectedItem;
            if (editor == null)
                return;

            // Use reflection to access EditorInfo properties since the WPF temp project
            // doesn't have a reference to Captura.Base
            var isCustomProp = editor.GetType().GetProperty("IsCustom");
            var exePathProp = editor.GetType().GetProperty("ExePath");
            if (isCustomProp == null || exePathProp == null)
                return;
            var isCustom = (bool)isCustomProp.GetValue(editor);
            var exePath = exePathProp.GetValue(editor) as string;
            
            // Only show dialog for the original "Custom..." item (no path yet)
            // If it already has a path, it's a user-selected custom editor - don't open dialog
            if (isCustom && string.IsNullOrWhiteSpace(exePath))
            {
                _selectionChanging = true;
                try
                {
                    var dialog = new OpenFileDialog
                    {
                        Title = "Select External Editor",
                        Filter = "Executable Files (*.exe)|*.exe|All Files (*.*)|*.*",
                        CheckFileExists = true
                    };

                    if (dialog.ShowDialog() == true)
                    {
                        vm.OnCustomSelected(dialog.FileName);
                    }
                    else
                    {
                        // User cancelled - revert to previous selection
                        var previous = vm.AvailableEditors.FirstOrDefault(x => !x.IsCustom);
                        if (previous != null)
                            vm.SelectedEditor = previous;
                    }
                }
                finally
                {
                    _selectionChanging = false;
                }
            }
        }
    }
}