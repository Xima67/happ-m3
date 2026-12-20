using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using HappM3.Services;

namespace HappM3;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _snackbarTimer;
    private FrameworkElement? _activeView;
    private int _toastGeneration;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = AppState.Current;

        _snackbarTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _snackbarTimer.Tick += (_, _) =>
        {
            _snackbarTimer.Stop();
            HideToast();
        };

        AppState.Current.Toast += ShowToast;
        AppState.Current.NavigationRequested += Navigate;
        Loaded += (_, _) =>
        {
            ShowPage("home");
            if (!App.IsSmokeTest)
            {
                AppState.Current.StartAutoUpdateCheck();
                AppState.Current.StartAutoRefreshSubscription();
            }
        };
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
        var target = page switch
        {
            "servers" => (FrameworkElement)ServersView,
            "settings" => SettingsView,
            _ => HomeView
        };

        if (_activeView == null)
        {
            HomeView.Visibility = ReferenceEquals(target, HomeView) ? Visibility.Visible : Visibility.Collapsed;
            ServersView.Visibility = ReferenceEquals(target, ServersView) ? Visibility.Visible : Visibility.Collapsed;
            SettingsView.Visibility = ReferenceEquals(target, SettingsView) ? Visibility.Visible : Visibility.Collapsed;
            target.Opacity = 1;
            _activeView = target;
            return;
        }
        if (ReferenceEquals(_activeView, target)) return;

        var previous = _activeView;
        _activeView = target;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(180);

        target.Visibility = Visibility.Visible;
        target.IsHitTestVisible = true;
        Panel.SetZIndex(target, 1);
        target.Opacity = 0;
        var transform = target.RenderTransform as TranslateTransform;
        if (transform == null)
        {
            transform = new TranslateTransform();
            target.RenderTransform = transform;
        }
        transform.X = 16;

        var fadeIn = new DoubleAnimation(0, 1, duration) { EasingFunction = ease };
        fadeIn.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_activeView, target)) return;
            target.BeginAnimation(UIElement.OpacityProperty, null);
            target.Opacity = 1;
            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.X = 0;
        };
        target.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        transform.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(16, 0, duration) { EasingFunction = ease });

        previous.IsHitTestVisible = false;
        Panel.SetZIndex(previous, 0);
        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            if (ReferenceEquals(_activeView, previous)) return;
            previous.BeginAnimation(UIElement.OpacityProperty, null);
            previous.Opacity = 1;
            previous.Visibility = Visibility.Collapsed;
        };
        previous.BeginAnimation(UIElement.OpacityProperty, fadeOut);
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
        _toastGeneration++;
        _snackbarTimer.Stop();
        _snackbarTimer.Start();
        if (Snackbar.Visibility == Visibility.Visible)
        {
            Snackbar.BeginAnimation(UIElement.OpacityProperty, null);
            Snackbar.Opacity = 1;
            if (Snackbar.RenderTransform is TranslateTransform current)
            {
                current.BeginAnimation(TranslateTransform.YProperty, null);
                current.Y = 0;
            }
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(180);
        Snackbar.Visibility = Visibility.Visible;
        Snackbar.Opacity = 0;
        var transform = Snackbar.RenderTransform as TranslateTransform;
        if (transform == null)
        {
            transform = new TranslateTransform();
            Snackbar.RenderTransform = transform;
        }
        transform.Y = 12;
        Snackbar.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        transform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(12, 0, duration) { EasingFunction = ease });
    }

    private void HideToast()
    {
        if (Snackbar.Visibility != Visibility.Visible) return;
        var generation = _toastGeneration;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (generation != _toastGeneration) return;
            Snackbar.BeginAnimation(UIElement.OpacityProperty, null);
            Snackbar.Opacity = 1;
            Snackbar.Visibility = Visibility.Collapsed;
        };
        Snackbar.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
