using FirstFloor.ModernUI.Presentation;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Captura.FFmpeg;
using Captura.Loc;
using Captura.Models;
using Captura.MouseKeyHook;
using Captura.ViewModels;
using Captura.Views;
using CommandLine;

namespace Captura
{
    public partial class App
    {
        public App()
        {
            SingleInstanceManager.SingleInstanceCheck();

            // Splash Screen should be created manually and after single-instance is checked
            ShowSplashScreen();
        }

        public static CmdOptions CmdOptions { get; private set; }

        static int _handlingUnhandledException;

        void App_OnDispatcherUnhandledException(object Sender, DispatcherUnhandledExceptionEventArgs Args)
        {
            Args.Handled = true;

            // Avoid re-entering the error UI when the handler itself fails.
            if (Interlocked.Exchange(ref _handlingUnhandledException, 1) == 1)
            {
                TryWriteCrashLog(Args.Exception, "Recursive unhandled UI exception");
                return;
            }

            try
            {
                TryWriteCrashLog(Args.Exception, "Unhandled UI exception");

                // The process may be out of memory; a XAML window would likely fail again.
                if (Args.Exception is OutOfMemoryException)
                {
                    ShowMinimalError(Args.Exception);
                    return;
                }

                new ErrorWindow(Args.Exception, Args.Exception.Message).ShowDialog();
            }
            catch (Exception e)
            {
                TryWriteCrashLog(e, "Failure while showing the error window");
                ShowMinimalError(Args.Exception);
            }
            finally
            {
                Volatile.Write(ref _handlingUnhandledException, 0);
            }
        }

        static string WriteCrashLog(Exception Exception, string Context)
        {
            var dir = Path.Combine(ServiceProvider.SettingsDir, "Crashes");

            Directory.CreateDirectory(dir);

            var fileName = $"{DateTime.Now:yyyy-MM-dd-HH-mm-ss-fff}-{Guid.NewGuid():N}.txt";
            var filePath = Path.Combine(dir, fileName);

            var sb = new StringBuilder();

            sb.AppendLine($"Context: {Context}");
            sb.AppendLine($"CapturaScreen: {typeof(App).Assembly.GetName().Version}");
            sb.AppendLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}");
            sb.AppendLine($"64-bit process: {Environment.Is64BitProcess}");
            sb.AppendLine($"Working set: {GetMemoryInfo()}");
            sb.AppendLine();
            sb.AppendLine(Exception?.ToString() ?? "Unknown exception");

            File.WriteAllText(filePath, sb.ToString());

            return filePath;
        }

        static void TryWriteCrashLog(Exception Exception, string Context)
        {
            try
            {
                WriteCrashLog(Exception, Context);
            }
            catch (Exception e)
            {
                // Never let crash logging hide the original exception.
                Debug.WriteLine($"Unable to write crash log: {e}");
            }
        }

        static string GetMemoryInfo()
        {
            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    return $"{process.WorkingSet64 / 1024 / 1024} MB (GC: {GC.GetTotalMemory(false) / 1024 / 1024} MB)";
                }
            }
            catch
            {
                return "unavailable";
            }
        }

        static void ShowMinimalError(Exception Exception)
        {
            try
            {
                MessageBox.Show(
                    $"CapturaScreen encontrou um erro inesperado.\n\n{Exception?.Message}\n\nOs detalhes foram salvos em Crash Logs.",
                    "CapturaScreen",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch
            {
                // If even the minimal dialog fails, the crash log is all we can provide.
            }
        }

        void ShowSplashScreen()
        {
            var splashScreen = new SplashScreen("Images/CapturaScreenLogo.png");
            splashScreen.Show(true);
        }

        void Application_Startup(object Sender, StartupEventArgs Args)
        {
            AppDomain.CurrentDomain.UnhandledException += OnCurrentDomainOnUnhandledException;

            ServiceProvider.LoadModule(new CoreModule());
            ServiceProvider.LoadModule(new ViewCoreModule());

            Parser.Default.ParseArguments<CmdOptions>(Args.Args)
                .WithParsed(M => CmdOptions = M);

            if (CmdOptions.Settings != null)
            {
                ServiceProvider.SettingsDir = CmdOptions.Settings;
            }

            var settings = ServiceProvider.Get<Settings>();

            InitTheme(settings);

            BindLanguageSetting(settings);

            BindKeymapSetting(settings);

            try
            {
                var ffmpegLocator = ServiceProvider.Get<FFmpegLocator>();
                var ffmpegParametersCollector = ServiceProvider.Get<FFmpegParametersCollector>();
                _ = Task.Run(() =>
                {
                    try
                    {
                        ffmpegLocator.EnsureLocated();

                        // After locating ffmpeg, refresh GPU encoder cache if a previous
                        // detection was poisoned by "ffmpeg.exe not found".
                        new GpuEncoderDetector().GetCache();

                        ffmpegParametersCollector.GetParametersAsync().GetAwaiter().GetResult();
                    }
                    catch
                    {
                        // Best-effort: ffmpeg auto-location / gpu detection / parameter warmup must not break startup.
                    }
                });
            }
            catch
            {
                // Best-effort: ffmpeg auto-location must not break startup.
            }
        }

        void OnCurrentDomainOnUnhandledException(object S, UnhandledExceptionEventArgs E)
        {
            var exception = E.ExceptionObject as Exception;

            TryWriteCrashLog(exception ?? new Exception(E.ExceptionObject?.ToString()), "Unhandled domain exception");

            if (exception != null && !(exception is OutOfMemoryException))
            {
                try
                {
                    Current.Dispatcher.Invoke(() => new ErrorWindow(exception, exception.Message).ShowDialog());
                }
                catch (Exception e)
                {
                    TryWriteCrashLog(e, "Failure while showing the domain error window");
                    ShowMinimalError(exception);
                }
            }
            else if (exception is OutOfMemoryException)
            {
                ShowMinimalError(exception);
            }

            Shutdown();
        }

        static void BindKeymapSetting(Settings Settings)
        {
            var keymap = ServiceProvider.Get<KeymapViewModel>();

            if (!string.IsNullOrWhiteSpace(Settings.Keystrokes.KeymapName))
            {
                var matched = keymap.AvailableKeymaps.FirstOrDefault(M => M.Name == Settings.Keystrokes.KeymapName);

                if (matched != null)
                    keymap.SelectedKeymap = matched;
            }

            keymap.PropertyChanged += (S, E) => Settings.Keystrokes.KeymapName = keymap.SelectedKeymap.Name;
        }

        static void BindLanguageSetting(Settings Settings)
        {
            var loc = LanguageManager.Instance;

            if (!string.IsNullOrWhiteSpace(Settings.UI.Language))
            {
                var matchedCulture = loc.AvailableCultures.FirstOrDefault(M => M.Name == Settings.UI.Language);

                if (matchedCulture != null)
                    loc.CurrentCulture = matchedCulture;
            }

            loc.LanguageChanged += L => Settings.UI.Language = L.Name;
        }

        static void InitTheme(Settings Settings)
        {
            if (!CmdOptions.Reset)
            {
                Settings.Load();
            }

            if (Settings.UI.DarkTheme)
            {
                AppearanceManager.Current.ThemeSource = AppearanceManager.DarkThemeSource;
            }

            var accent = Settings.UI.AccentColor;

            if (!string.IsNullOrEmpty(accent))
            {
                AppearanceManager.Current.AccentColor = WpfExtensions.ParseColor(accent);
            }
        }
    }
}