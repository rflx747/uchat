using System.Windows;

namespace LumioWpf;

public partial class NewChatWindow : Window
{
    public string Username { get; private set; } = "";

    public NewChatWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => UsernameInput.Focus();
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(UsernameInput.Text))
        {
            ErrorText.Text = "Enter a username.";
            return;
        }

        Username = UsernameInput.Text.Trim();
        DialogResult = true;
    }
}
