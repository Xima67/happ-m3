using System.Windows;
using System.Windows.Controls;
using HappM3.Services;

namespace HappM3.Views;

public partial class AddServerWindow : Window
{
    private bool _working;

    public AddServerWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => InputBox.Focus();
    }

    private void InputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ErrorText != null) ErrorText.Visibility = Visibility.Collapsed;
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = Clipboard.GetText();
            if (!string.IsNullOrEmpty(text))
            {
                InputBox.Text = text;
                InputBox.CaretIndex = text.Length;
            }
        }
        catch
        {
        }
        InputBox.Focus();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        var text = InputBox.Text ?? "";
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowError("Вставьте ссылку или подписку.");
            return;
        }
        _working = true;
        AddButton.IsEnabled = false;
        PasteButton.IsEnabled = false;
        try
        {
            var added = await AppState.Current.ImportTextAsync(text);
            if (added > 0)
            {
                DialogResult = true;
                return;
            }
            var reason = AppState.Current.LastImportError;
            ShowError(string.IsNullOrWhiteSpace(reason)
                ? "Не удалось добавить серверы. Проверьте ссылки и подключение к интернету."
                : reason);
        }
        finally
        {
            _working = false;
            AddButton.IsEnabled = true;
            PasteButton.IsEnabled = true;
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
