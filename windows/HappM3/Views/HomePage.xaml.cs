using System.Windows;
using System.Windows.Controls;
using HappM3.Services;

namespace HappM3.Views;

public partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
    }

    private async void PowerButton_Click(object sender, RoutedEventArgs e)
    {
        await AppState.Current.ToggleAsync();
    }

    private void SelectedServer_Click(object sender, RoutedEventArgs e)
    {
        AppState.Current.RequestNavigation("servers");
    }
}
