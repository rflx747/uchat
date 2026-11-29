using System.Windows;
using Wpf.Ui.Controls;
using LumioWpf.Services;

namespace LumioWpf;

public partial class ChatWindow : FluentWindow
{
    public ChatWindow()
    {
        InitializeComponent();

       PinnedChatsList.ItemsSource =
    new System.Collections.ObjectModel.ObservableCollection<PinnedChat>();
    }

    private void Navigate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
            ShowSection(element.Tag?.ToString() ?? "Chats");
    }

    private void TopNavigate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button button &&
            button.Content is System.Windows.Controls.StackPanel panel)
        {
            foreach (var child in panel.Children)
            {
                if (child is System.Windows.Controls.TextBlock text)
                {
                    ShowSection(text.Text);
                    return;
                }
            }
        }
    }

    private void ShowSection(string section)
    {
        bool isChats = section == "Chats";

        ChatsArea.Visibility = isChats
            ? Visibility.Visible
            : Visibility.Collapsed;

        ChatInformation.Visibility = isChats
            ? Visibility.Visible
            : Visibility.Collapsed;

        SectionHost.Visibility = isChats
            ? Visibility.Collapsed
            : Visibility.Visible;

        SectionHost.Content = section switch
        {
            "Home" => new Views.HomeView(),
            "Contacts" => new Views.ContactsView(),
            "Schedule" => new Views.ScheduleView(),
            "Tasks" => new Views.TasksView(),
            "Files" => new Views.FilesView(),
            "Profile" => new Views.ProfileView(),
            "Settings" => new Views.SettingsView(),
            _ => null
        };
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        ShowSection("Chats");
    }

   private async void Logout_Click(object sender, RoutedEventArgs e)
    {
        if (sender is UIElement button)
            button.IsEnabled = false;

        await UchatClientService.Instance.LogoutAsync();

        var login = new MainWindow();
        Application.Current.MainWindow = login;
        login.Show();
        Close();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

}

public class PinnedChat
{
    public string Name { get; }
    public SymbolRegular Icon { get; }
    public Visibility Online { get; }
    public bool IsExpanded { get; }
    public string LastMessage { get; }
    public int Unread { get; }

    public PinnedChat(
        string name,
        SymbolRegular icon,
        bool online,
        bool isExpanded = false,
        string lastMessage = "",
        int unread = 0)
    {
        Name = name;
        Icon = icon;
        Online = online
            ? Visibility.Visible
            : Visibility.Collapsed;

        IsExpanded = isExpanded;
        LastMessage = lastMessage;
        Unread = unread;
    }
}
