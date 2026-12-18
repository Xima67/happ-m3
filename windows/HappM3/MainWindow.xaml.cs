using System.Windows;
using System.Windows.Threading;
using HappM3.Services;

namespace HappM3;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _snackbarTimer;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = AppState.Current;

        _snackbarTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _snackbarTimer.Tick += (_, _) =>
        {
            _snackbarTimer.Stop();
            Snackbar.Visibility = Visibility.Collapsed;
        };

        AppState.Current.Toast += ShowToast;
        AppState.Current.NavigationRequested += Navigate;
        Loaded += (_, _) => ShowPage("home");
        Closed += (_, _) =>
        {
            _snackbarTimer.Stop();
            AppState.Current.Toast -= ShowToast;
            AppState.Current.NavigationRequested -= Navigate;
        };
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (sender is FrameworkElement fe && fe.Tag is string page) ShowPage(page);
    }

    private void Navigate(string page)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => Navigate(page)));
            return;
        }
        switch (page)
        {
            case "servers":
                NavServers.IsChecked = true;
                break;
            case "settings":
                NavSettings.IsChecked = true;
                break;
            default:
                page = "home";
                NavHome.IsChecked = true;
                break;
        }
        ShowPage(page);
    }

    private void ShowPage(string page)
    {
        if (HomeView == null) return;
        HomeView.Visibility = page == "home" ? Visibility.Visible : Visibility.Collapsed;
        ServersView.Visibility = page == "servers" ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = page == "settings" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowToast(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => ShowToast(message)));
            return;
        }
        if (string.IsNullOrWhiteSpace(message)) return;
        SnackbarText.Text = message;
        Snackbar.Visibility = Visibility.Visible;
        _snackbarTimer.Stop();
        _snackbarTimer.Start();
    }
}
