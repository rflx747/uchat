using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace LumioWpf;

public partial class MainWindow : FluentWindow
{

    private void ThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        Themes.ThemeManager.Toggle();
        UpdateThemeIcon();
    }

    private void UpdateThemeIcon()
    {
        ThemeIcon.Symbol = Themes.ThemeManager.IsLight
            ? SymbolRegular.WeatherSunny24
            : SymbolRegular.WeatherMoon24;
    }
<<<<<<< HEAD
    private static readonly SolidColorBrush ErrorBrush =
        new(Color.FromRgb(255, 113, 141));

    private static readonly SolidColorBrush SuccessBrush =
        new(Color.FromRgb(125, 211, 165));

    public MainWindow()
=======
public MainWindow()
>>>>>>> develop-vsokolov
    {
        InitializeComponent();
        UpdateThemeIcon();
    }

    private void ExitButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ShowRegister_Click(object sender, RoutedEventArgs e)
    {
        LoginError.Visibility = Visibility.Collapsed;
        RegisterError.Visibility = Visibility.Collapsed;

        LoginPanel.Visibility = Visibility.Collapsed;
        RegisterScroll.Visibility = Visibility.Visible;
        RegisterPanel.Visibility = Visibility.Visible;
    }

    private void ShowLogin_Click(object sender, RoutedEventArgs e)
    {
        RegisterError.Visibility = Visibility.Collapsed;
        LoginError.Visibility = Visibility.Collapsed;

        RegisterPanel.Visibility = Visibility.Collapsed;
        RegisterScroll.Visibility = Visibility.Collapsed;
        LoginPanel.Visibility = Visibility.Visible;
    }

    private void SignIn_Click(object sender, RoutedEventArgs e)
    {
        string username = UsernameInput.Text.Trim();
        string password = PasswordInput.Password;

        LoginError.Foreground = new SolidColorBrush(
            Color.FromRgb(255, 113, 141));

        LoginError.Visibility = Visibility.Visible;

        if (string.IsNullOrWhiteSpace(username))
        {
            LoginError.Text = "Enter your username";
            return;
        }

        if (string.IsNullOrEmpty(password))
        {
            LoginError.Text = "Enter your password";
            return;
        }

        LoginError.Foreground = new SolidColorBrush(
            Color.FromRgb(125, 211, 165));

        ChatWindow chatWindow = new ChatWindow();

Application.Current.MainWindow = chatWindow;

chatWindow.Show();

Close();
    }

    private void Register_Click(object sender, RoutedEventArgs e)
    {
        string username = RegisterUsername.Text.Trim();
        string password = RegisterPassword.Password;
        string confirm = ConfirmPassword.Password;

        RegisterError.Foreground = new SolidColorBrush(
            Color.FromRgb(255, 113, 141));

        RegisterError.Visibility = Visibility.Visible;

        if (string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrEmpty(password) ||
            string.IsNullOrEmpty(confirm))
        {
            RegisterError.Text = "Please fill in all fields";
            return;
        }

<<<<<<< HEAD
=======


>>>>>>> develop-vsokolov
        if (password.Length < 8)
        {
            RegisterError.Text =
                "Password must contain at least 8 characters";
            return;
        }

        if (password != confirm)
        {
            RegisterError.Text = "Passwords do not match";
            return;
        }

        RegisterError.Foreground = new SolidColorBrush(
            Color.FromRgb(125, 211, 165));

        RegisterError.Text =
            "Fields validated. Server connection required";
    }
}
