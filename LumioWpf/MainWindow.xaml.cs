using System.Windows;
using System.Windows.Media;
using LumioWpf.Services;
using Wpf.Ui.Controls;

namespace LumioWpf;

public partial class MainWindow : FluentWindow
{
    private static readonly SolidColorBrush ErrorBrush =
        new(Color.FromRgb(255, 113, 141));

    private static readonly SolidColorBrush SuccessBrush =
        new(Color.FromRgb(125, 211, 165));

    public MainWindow()
    {
    InitializeComponent();
    UpdateThemeIcon();
    Loaded += (_, _) =>
    {
        if (PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource source)
            source.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
    };
    }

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

    private void ExitButton_Click(object sender, RoutedEventArgs e)
    {
        UchatClientService.Instance.Disconnect();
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

    private async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        string username = UsernameInput.Text.Trim();
        string password = PasswordInput.Password;
        bool rememberMe = RememberMeInput.IsChecked == true;

        LoginError.Foreground = ErrorBrush;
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

        var button = sender as UIElement;
        if (button is not null) button.IsEnabled = false;

        try
        {
            LoginError.Foreground = SuccessBrush;
            LoginError.Text = "Signing in...";

            var res = await UchatClientService.Instance.LoginAsync(username, password, rememberMe);
            if (!res.Success)
            {
                LoginError.Foreground = ErrorBrush;
                LoginError.Text = res.ErrorMessage ?? "Sign in failed";
                return;
            }

            OpenChatWindow();
        }
        finally
        {
            if (button is not null) button.IsEnabled = true;
        }
    }

    private async void Register_Click(object sender, RoutedEventArgs e)
    {
        string username = RegisterUsername.Text.Trim();
        string password = RegisterPassword.Password;
        string confirm = ConfirmPassword.Password;

        RegisterError.Foreground = ErrorBrush;
        RegisterError.Visibility = Visibility.Visible;

        if (string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrEmpty(password) ||
            string.IsNullOrEmpty(confirm))
        {
            RegisterError.Text = "Please fill in all fields";
            return;
        }

        if (password.Length < 8)
        {
            RegisterError.Text = "Password must contain at least 8 characters";
            return;
        }

        if (password != confirm)
        {
            RegisterError.Text = "Passwords do not match";
            return;
        }

        var button = sender as UIElement;
        if (button is not null) button.IsEnabled = false;

        try
        {
            RegisterError.Foreground = SuccessBrush;
            RegisterError.Text = "Creating account...";

            var res = await UchatClientService.Instance.RegisterAsync(username, password);
            if (!res.Success)
            {
                RegisterError.Foreground = ErrorBrush;
                RegisterError.Text = res.ErrorMessage ?? "Registration failed";
                return;
            }

            OpenChatWindow();
        }
        finally
        {
            if (button is not null) button.IsEnabled = true;
        }
    }

    private void OpenChatWindow()
    {
        var chatWindow = new ChatWindow();
        Application.Current.MainWindow = chatWindow;
        chatWindow.Show();
        Close();
    }
}