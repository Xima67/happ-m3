using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using HappM3.Linux.Services;

namespace HappM3.Linux.Views;

public partial class MainWindow : Window
{
    private LinuxAppState? _state;
    private DispatcherTimer? _toastTimer;
    private string _currentPage = "home";

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_state != null)
        {
            _state.PropertyChanged -= State_PropertyChanged;
            _state.ToastRequested -= OnToast;
        }
        _state = DataContext as LinuxAppState;
        if (_state != null)
        {
            _state.PropertyChanged += State_PropertyChanged;
            _state.ToastRequested += OnToast;
            ShowPage(_currentPage);
        }
    }

    private void State_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        UpdateNavVisuals();
    }

    private void OnNavHome(object? sender, RoutedEventArgs e) => ShowPage("home");
    private void OnNavServers(object? sender, RoutedEventArgs e) => ShowPage("servers");
    private void OnNavSettings(object? sender, RoutedEventArgs e) => ShowPage("settings");

    private void ShowPage(string page)
    {
        _currentPage = page;
        if (HomeView == null) return;
        HomeView.IsVisible = page == "home";
        ServersView.IsVisible = page == "servers";
        SettingsView.IsVisible = page == "settings";
        UpdateNavVisuals();
    }

    private void UpdateNavVisuals()
    {
        var state = _state;
        if (state == null || NavHome == null) return;
        SetNav(NavHome, _currentPage == "home", state);
        SetNav(NavServers, _currentPage == "servers", state);
        SetNav(NavSettings, _currentPage == "settings", state);
    }

    private static void SetNav(Button button, bool active, LinuxAppState state)
    {
        button.Background = active ? state.SecondaryContainerBrush : Brushes.Transparent;
        button.Foreground = active ? state.OnSecondaryContainerBrush : state.OnSurfaceVariantBrush;
        button.FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;
    }

    private async void OnPowerClick(object? sender, RoutedEventArgs e)
    {
        if (_state != null) await _state.ToggleAsync();
    }

    private async void OnImportClick(object? sender, RoutedEventArgs e)
    {
        if (_state == null) return;
        var text = ImportBox.Text ?? "";
        var added = await _state.ImportTextAsync(text);
        if (added > 0) ImportBox.Text = "";
    }

    private async void OnRefreshSubClick(object? sender, RoutedEventArgs e)
    {
        if (_state != null) await _state.RefreshSubscriptionAsync();
    }

    private async void OnPingAllClick(object? sender, RoutedEventArgs e)
    {
        if (_state != null) await _state.PingAllAsync();
    }

    private void OnSelectProfileClick(object? sender, RoutedEventArgs e)
    {
        if (_state != null && sender is Control control && control.DataContext is ProfileVm vm)
            _state.SelectProfile(vm);
    }

    private async void OnPingProfileClick(object? sender, RoutedEventArgs e)
    {
        if (_state != null && sender is Control control && control.DataContext is ProfileVm vm)
            await _state.PingProfileAsync(vm);
    }

    private void OnDeleteProfileClick(object? sender, RoutedEventArgs e)
    {
        if (_state != null && sender is Control control && control.DataContext is ProfileVm vm)
            _state.RemoveProfile(vm);
    }

    private void OnSeedClick(object? sender, RoutedEventArgs e)
    {
        if (_state != null && sender is Control control && control.DataContext is SeedSwatch swatch)
            _state.SetSeedColor(swatch.Hex);
    }

    private void OnApplyMtuClick(object? sender, RoutedEventArgs e)
    {
        _state?.ApplyMtu();
    }

    private void OnToast(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (ToastText == null || ToastBorder == null) return;
            ToastText.Text = message;
            ToastBorder.IsVisible = true;
            _toastTimer?.Stop();
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
            _toastTimer.Tick += (_, _) =>
            {
                _toastTimer?.Stop();
                ToastBorder.IsVisible = false;
            };
            _toastTimer.Start();
        });
    }
}
