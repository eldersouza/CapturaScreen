using System;
using System.Diagnostics;
using System.Windows;
using Captura.Loc;
using Captura.Views;

namespace Captura.Models
{
    class MainWindowProvider : IMainWindow
    {
        readonly Func<Window> _window;

        public MainWindowProvider(Func<Window> Window)
        {
            _window = Window;
        }

        public bool IsVisible
        {
            get => _window.Invoke().IsVisible;
            set
            {
                if (value)
                    _window.Invoke().Show();
                else _window.Invoke().Hide();
            }
        }

        public bool IsMinimized
        {
            get => _window.Invoke().WindowState == WindowState.Minimized;
            set => _window.Invoke().WindowState = value ? WindowState.Minimized : WindowState.Normal;
        }

        public void EditImage(string FileName)
        {
            var settings = ServiceProvider.Get<Settings>().ScreenShots;
            var editorValue = settings.ExternalEditor;

            if (string.IsNullOrWhiteSpace(editorValue))
            {
                editorValue = "mspaint";
            }

            try
            {
                // Check if it's a UWP AUMID (contains ! and typically has package family name format)
                if (IsUwpAumid(editorValue))
                {
                    LaunchUwpEditor(editorValue, FileName);
                }
                else
                {
                    Process.Start(editorValue, $"\"{FileName}\"");
                }
            }
            catch (Exception ex)
            {
                var messageProvider = ServiceProvider.Get<IMessageProvider>();
                var loc = ServiceProvider.Get<ILocalizationProvider>();
                messageProvider.ShowException(ex, $"Failed to open external editor: {editorValue}");
            }
        }

        static bool IsUwpAumid(string value)
        {
            // UWP AUMIDs typically contain ! and follow pattern: PackageFamilyName!AppId
            return value.Contains("!") && !value.Contains("\\") && !value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        }

        static void LaunchUwpEditor(string aumid, string fileName)
        {
            try
            {
                // Use shell:AppsFolder protocol to launch UWP app with file
                // Format: explorer.exe shell:AppsFolder\<AUMID> "filePath"
                var arguments = $"shell:AppsFolder\\{aumid} \"{fileName}\"";
                Process.Start("explorer.exe", arguments);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainWindowProvider] Failed to launch UWP editor: {ex.Message}");
                
                // Fallback: let system handle the file association
                try
                {
                    Process.Start(fileName);
                }
                catch
                {
                    // Ignore - error already handled by caller
                }
            }
        }

        public void TrimMedia(string FileName)
        {
            var win = new TrimmerWindow();

            win.Open(FileName);

            win.ShowAndFocus();
        }

        public void UploadToYouTube(string FileName)
        {
            var win = new YouTubeUploaderWindow();

            win.Open(FileName);

            win.ShowAndFocus();
        }
    }
}
