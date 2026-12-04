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
            var editorPath = settings.ExternalEditor;

            if (string.IsNullOrWhiteSpace(editorPath))
            {
                editorPath = "mspaint";
            }

            try
            {
                Process.Start(editorPath, $"\"{FileName}\"");
            }
            catch (Exception ex)
            {
                var messageProvider = ServiceProvider.Get<IMessageProvider>();
                var loc = ServiceProvider.Get<ILocalizationProvider>();
                messageProvider.ShowException(ex, $"Failed to open external editor: {editorPath}");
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
