using System;
using System.Linq;
using System.Windows;

namespace LumioWpf;

public partial class NotificationWindow : Window
{
    public NotificationWindow(string message, string? title = null)
    {
        InitializeComponent();

        if (!string.IsNullOrWhiteSpace(title)
            && !string.Equals(title, "Lumio", StringComparison.OrdinalIgnoreCase))
        {
            Title = title;
            TitleText.Text = title;
        }

        MessageText.Text = message;
    }

    public static void Show(Window? owner, string message, string? title = null)
    {
        var dialog = new NotificationWindow(message, title);

        var resolvedOwner = owner
            ?? Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
            ?? Application.Current?.MainWindow;

        if (resolvedOwner != null
            && resolvedOwner.IsLoaded
            && resolvedOwner.IsVisible
            && !ReferenceEquals(resolvedOwner, dialog))
        {
            dialog.Owner = resolvedOwner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
