using System.Windows;
using Wpf.Ui.Controls;
using LumioWpf.Services;

namespace LumioWpf;

public partial class ChatWindow : FluentWindow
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
public ChatWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateNavigation(this, "Chats");
        UpdateThemeIcon();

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

    private void UpdateNavigation(DependencyObject parent, string section)
    {
        if (parent is Wpf.Ui.Controls.Button button &&
            button.Tag is string tag &&
            tag is "Home" or "Chats" or "Contacts" or "Schedule"
                or "Tasks" or "Files" or "Profile" or "Settings")
        {
            bool active = tag == section;

            if (active)
            {
                button.SetResourceReference(
                    System.Windows.Controls.Control.BackgroundProperty,
                    "Brush900D30");

                button.Foreground = System.Windows.Media.Brushes.White;
            }
            else
            {
                button.Background = System.Windows.Media.Brushes.Transparent;

                button.SetResourceReference(
                    System.Windows.Controls.Control.ForegroundProperty,
                    "BrushFFF5F6");
            }
        }

        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            UpdateNavigation(
                System.Windows.Media.VisualTreeHelper.GetChild(parent, i),
                section);
        }
    }

    private void ShowSection(string section)
    {
        UpdateNavigation(this, section);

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






    private readonly System.Collections.Generic.List<ChatEntry> chats = new();

    private string currentChatFilter = "All";

    private void CreateGroup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new CreateGroupWindow
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            chats.Add(new ChatEntry
            {
                Name = dialog.GroupName,
                Type = dialog.IsStudyGroup
                    ? "Study group"
                    : "Regular group"
            });

            currentChatFilter = "All";
            ChatSearch.Text = "";
            RefreshChats();
        }
    }

    private void ChatSearch_Changed(
        object sender,
        System.Windows.Controls.TextChangedEventArgs e)
    {
        RefreshChats();
    }

    private void ChatFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            currentChatFilter = element.Tag?.ToString() ?? "All";
            RefreshChats();
        }
    }

    private void RefreshChats()
    {
        if (ChatList == null || ChatSearch == null || EmptyChatsText == null)
            return;

        var filtered = System.Linq.Enumerable.Where(chats, chat =>
            (currentChatFilter == "All" ||
             (currentChatFilter == "Private" && chat.Type == "Private") ||
             (currentChatFilter == "Groups" && chat.Type != "Private"))
            &&
            chat.Name.Contains(
                ChatSearch.Text,
                System.StringComparison.OrdinalIgnoreCase));

        var result = System.Linq.Enumerable.ToList(filtered);

        ChatList.ItemsSource = result;

        EmptyChatsText.Visibility = result.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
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


public class ChatEntry
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";

    public string DisplayName => $"{Name} - {Type}";
}
