using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using HappM3.Linux.Services;
using HappM3.Linux.Views;

namespace HappM3.Linux;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var state = new LinuxAppState();
            state.Initialize();
            var window = new MainWindow { DataContext = state };
            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) =>
            {
                try
                {
                    Task.Run(() => state.ShutdownAsync()).Wait(6000);
                }
                catch
                {
                }
            };
            window.Opened += (_, _) =>
            {
                state.StartAutoRefreshSubscription();
                if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--autoconnect", StringComparison.OrdinalIgnoreCase)))
                    _ = state.ToggleAsync();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
