using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HappM3.Services;

namespace HappM3.Views;

public partial class ServersPage : UserControl
{
    public ServersPage()
    {
        InitializeComponent();
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new AddServerWindow { Owner = Window.GetWindow(this) };
        dialog.ShowDialog();
    }

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        if (SortButton.ContextMenu == null) return;
        SortByNameItem.IsChecked = !AppState.Current.SortByPing;
        SortByPingItem.IsChecked = AppState.Current.SortByPing;
        SortButton.ContextMenu.PlacementTarget = SortButton;
        SortButton.ContextMenu.Placement = PlacementMode.Bottom;
        SortButton.ContextMenu.IsOpen = true;
    }

    private void SortByName_Click(object sender, RoutedEventArgs e)
    {
        AppState.Current.SetSortByPing(false);
    }

    private void SortByPing_Click(object sender, RoutedEventArgs e)
    {
        AppState.Current.SetSortByPing(true);
    }

    private async void PingAll_Click(object sender, RoutedEventArgs e)
    {
        await AppState.Current.PingAllAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await AppState.Current.RefreshSubscriptionAsync();
    }

    private async void Ping_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ProfileVm vm)
            await AppState.Current.PingProfileAsync(vm);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ProfileVm vm)
            AppState.Current.RemoveProfile(vm);
    }

    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
        if (sender is FrameworkElement fe && fe.DataContext is ProfileVm vm)
            AppState.Current.SelectProfile(vm);
    }

    private static bool IsInsideButton(DependencyObject? d)
    {
        try
        {
            while (d != null)
            {
                if (d is ButtonBase) return true;
                if (d is Visual || d is Visual3D)
                {
                    d = VisualTreeHelper.GetParent(d);
                }
                else if (d is ContentElement ce)
                {
                    d = ContentOperations.GetParent(ce) ?? LogicalTreeHelper.GetParent(d);
                }
                else
                {
                    d = LogicalTreeHelper.GetParent(d);
                }
            }
        }
        catch
        {
        }
        return false;
    }
}
