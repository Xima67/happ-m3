using System.IO;
using System.Windows;
using System.Windows.Threading;
using HappM3.Services;

namespace HappM3;

public partial class App : Application
{
    internal static bool IsSmokeTest { get; private set; }

    internal static void LogError(string context, Exception ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HappM3");
            Directory.CreateDirectory(dir);
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}: {ex}{Environment.NewLine}";
            File.AppendAllText(Path.Combine(dir, "error.log"), line);
        }
        catch
        {
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            LogError("DispatcherUnhandledException", args.Exception);
            if (MainWindow == null)
            {
                Shutdown(1);
                return;
            }
            AppState.Current.ReportError("Непредвиденная ошибка: " + args.Exception.Message);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) LogError("AppDomain.UnhandledException", ex);
        };

        try
        {
            var autoConnect = e.Args.Any(a => string.Equals(a, "--autoconnect", StringComparison.OrdinalIgnoreCase));
            IsSmokeTest = e.Args.Any(a => string.Equals(a, "--smoke-test", StringComparison.OrdinalIgnoreCase));
            var state = AppState.Current;
            state.Initialize();

            var window = new MainWindow();
            MainWindow = window;
            if (IsSmokeTest)
            {
                window.ShowInTaskbar = false;
                window.ShowActivated = false;
                window.Opacity = 0;
            }
            window.Show();

            if (IsSmokeTest)
            {
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Shutdown(0)));
                return;
            }

            if (autoConnect)
            {
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                    new Action(async () => await state.ConnectAsync()));
            }
        }
        catch (Exception ex)
        {
            LogError("OnStartup", ex);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Task.Run(() => AppState.Current.ShutdownAsync()).Wait(8000);
        }
        catch
        {
        }
        base.OnExit(e);
    }
}
