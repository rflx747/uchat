using System.Windows;
using System.Windows.Controls;
using LumioWpf.Services;

namespace LumioWpf.Views;

public partial class ProfileView : UserControl
{
    public ProfileView()
    {
        InitializeComponent();
        RefreshProfile();
    }

    private async void Logout_Click(object sender, RoutedEventArgs e)
    {
        if (sender is UIElement button)
            button.IsEnabled = false;

        await UchatClientService.Instance.LogoutAsync();

        var currentWindow = Window.GetWindow(this);
        var login = new MainWindow();
        Application.Current.MainWindow = login;
        login.Show();
        currentWindow?.Close();
    }
}
