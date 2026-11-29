using System.Windows;
using System.Windows.Controls;

namespace LumioWpf.Views;

public partial class ProfileView : UserControl
{
    public ProfileView()
    {
        InitializeComponent();
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        var currentWindow = Window.GetWindow(this);
        var login = new MainWindow();

        Application.Current.MainWindow = login;
        login.Show();

        currentWindow?.Close();
    }
}
