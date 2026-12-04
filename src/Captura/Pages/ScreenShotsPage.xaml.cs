using System.Linq;
using System.Windows;
using Microsoft.Win32;
using Captura.ViewModels;

namespace Captura
{
    public partial class ScreenShotsPage
    {
        bool _selectionChanging;

        public ScreenShotsPage()
        {
            InitializeComponent();
        }

        void EditorComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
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
            var caminhoExeProp = editor.GetType().GetProperty("CaminhoExe");
            if (isCustomProp == null || caminhoExeProp == null)
                return;
            var isCustom = (bool)isCustomProp.GetValue(editor);
            var caminhoExe = caminhoExeProp.GetValue(editor) as string;
            
            // Only show dialog for the original "Custom..." item (no path yet)
            // If it already has a path, it's a user-selected custom editor - don't open dialog
            if (isCustom && string.IsNullOrWhiteSpace(caminhoExe))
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
