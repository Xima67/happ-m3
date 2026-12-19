using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HappM3.Services;

namespace HappM3.Views;

public partial class SettingsPage : UserControl
{
    private bool _syncing = true;

    public SettingsPage()
    {
        InitializeComponent();
        SyncColorSliders();
        SyncMtuBox();
        SyncSubUrlBox();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AppState.Current.PropertyChanged -= OnStateChanged;
        AppState.Current.PropertyChanged += OnStateChanged;
        SyncColorSliders();
        SyncMtuBox();
        SyncSubUrlBox();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        AppState.Current.PropertyChanged -= OnStateChanged;
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        var name = e.PropertyName;
        if (string.IsNullOrEmpty(name))
        {
            if (!AnySliderActive()) SyncColorSliders();
            if (MtuBox != null && !MtuBox.IsKeyboardFocusWithin) SyncMtuBox();
            if (SubUrlBox != null && !SubUrlBox.IsKeyboardFocusWithin) SyncSubUrlBox();
        }
        else if (name is nameof(AppState.CustomHue) or nameof(AppState.CustomSatPct) or nameof(AppState.CustomLightPct))
        {
            if (!AnySliderActive()) SyncColorSliders();
        }
        else if (name is nameof(AppState.Mtu))
        {
            if (MtuBox != null && !MtuBox.IsKeyboardFocusWithin) SyncMtuBox();
        }
        else if (name is nameof(AppState.SubscriptionUrl))
        {
            if (SubUrlBox != null && !SubUrlBox.IsKeyboardFocusWithin) SyncSubUrlBox();
        }
    }

    private bool AnySliderActive()
    {
        if (HueSlider == null || SatSlider == null || LightSlider == null) return false;
        return HueSlider.IsMouseCaptureWithin || SatSlider.IsMouseCaptureWithin || LightSlider.IsMouseCaptureWithin
               || HueSlider.IsKeyboardFocusWithin || SatSlider.IsKeyboardFocusWithin || LightSlider.IsKeyboardFocusWithin;
    }

    private void SyncColorSliders()
    {
        if (HueSlider == null || SatSlider == null || LightSlider == null) return;
        _syncing = true;
        try
        {
            HueSlider.Value = AppState.Current.CustomHue;
            SatSlider.Value = AppState.Current.CustomSatPct;
            LightSlider.Value = AppState.Current.CustomLightPct;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void SyncMtuBox()
    {
        if (MtuBox == null) return;
        var text = AppState.Current.Mtu.ToString();
        if (MtuBox.Text != text) MtuBox.Text = text;
    }

    private void SyncSubUrlBox()
    {
        if (SubUrlBox == null) return;
        var value = AppState.Current.SubscriptionUrl;
        if (SubUrlBox.Text != value) SubUrlBox.Text = value;
    }

    private void ThemeChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string mode) AppState.Current.SetThemeMode(mode);
    }

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string hex) AppState.Current.SetSeedColor(hex);
    }

    private void ColorSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || HueSlider == null || SatSlider == null || LightSlider == null) return;
        AppState.Current.SetSeedFromHsl(HueSlider.Value, SatSlider.Value / 100.0, LightSlider.Value / 100.0);
    }

    private void ModeChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string mode) AppState.Current.SetConnectionMode(mode);
    }

    private void SystemProxyToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox cb) AppState.Current.SetSetSystemProxy(cb.IsChecked == true);
    }

    private void MtuBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = e.Text.Any(c => !char.IsDigit(c));
    }

    private void MtuBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        CommitMtu();
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    private void MtuBox_LostFocus(object sender, RoutedEventArgs e)
    {
        CommitMtu();
    }

    private void CommitMtu()
    {
        if (MtuBox == null) return;
        if (int.TryParse(MtuBox.Text.Trim(), out var value) && value >= 576 && value <= 9000)
            AppState.Current.SetMtu(value);
        MtuBox.Text = AppState.Current.Mtu.ToString();
    }

    private void SubUrlBox_LostFocus(object sender, RoutedEventArgs e)
    {
        AppState.Current.SetSubscriptionUrl(SubUrlBox.Text);
        SyncSubUrlBox();
    }

    private void PasteSubUrl_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!Clipboard.ContainsText()) return;
            var text = Clipboard.GetText().Trim();
            if (text.Length == 0) return;
            SubUrlBox.Text = text;
            SubUrlBox.CaretIndex = text.Length;
            AppState.Current.SetSubscriptionUrl(text);
            SubUrlBox.Focus();
            Keyboard.Focus(SubUrlBox);
        }
        catch
        {
        }
    }

    private async void LoadSubscription_Click(object sender, RoutedEventArgs e)
    {
        AppState.Current.SetSubscriptionUrl(SubUrlBox.Text);
        SyncSubUrlBox();
        await AppState.Current.RefreshSubscriptionAsync();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        await AppState.Current.CheckForUpdatesAsync(manual: true);
    }

    private async void DownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        await AppState.Current.DownloadUpdateAsync();
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        await AppState.Current.InstallUpdateAndRestartAsync();
    }

    private void CancelUpdate_Click(object sender, RoutedEventArgs e)
    {
        AppState.Current.CancelUpdateDownload();
    }

    private void AutoUpdateToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox cb) AppState.Current.SetAutoCheckUpdates(cb.IsChecked == true);
    }
}
