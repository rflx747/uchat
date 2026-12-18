using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumioWpf.Services;
using Uchat.Shared.Contracts;
using Wpf.Ui.Controls;

namespace LumioWpf;

public partial class ChatWindow : FluentWindow
{
    public bool StartOnHome { get; set; } = true;

    private static readonly SolidColorBrush MutedUnreadBadgeBrush = new(Color.FromRgb(0x6B, 0x72, 0x80));
    private static readonly SolidColorBrush ActiveMutedUnreadBadgeBrush = new(Color.FromArgb(0x66, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush ActiveMutedUnreadTextBrush = new(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF));

    public int TotalUnreadCount => chats.Sum(c => c.UnreadCount);
    public event Action<int>? UnreadCountChanged;

    private void UpdateUnreadBadges()
    {
        int total = TotalUnreadCount;
        bool hasUnmutedUnread = chats.Any(c => c.UnreadCount > 0 && !c.IsMuted);
        bool isChatsActive = string.Equals(currentSection, "Chats", StringComparison.Ordinal);

        if (ChatsBadge != null && ChatsBadgeCount != null)
        {
            ChatsBadgeCount.Text = total > 99 ? "99+" : total.ToString();
            ChatsBadge.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;

            if (total > 0)
            {
                if (isChatsActive)
                {
                    if (hasUnmutedUnread)
                    {
                        ChatsBadge.Background = System.Windows.Media.Brushes.White;
                        ChatsBadgeCount.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Brush900D30");
                    }
                    else
                    {
                        ChatsBadge.Background = ActiveMutedUnreadBadgeBrush;
                        ChatsBadgeCount.Foreground = ActiveMutedUnreadTextBrush;
                    }
                }
                else
                {
                    ChatsBadgeCount.Foreground = System.Windows.Media.Brushes.White;
                    if (hasUnmutedUnread)
                        ChatsBadge.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "BrushB51640");
                    else
                        ChatsBadge.Background = MutedUnreadBadgeBrush;
                }
            }
        }

        RefreshPinnedChats();
        UnreadCountChanged?.Invoke(total);
    }

    private async Task MarkChatReadOnServerAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        int maxId = chat.Messages.Count > 0 ? chat.Messages.Max(m => m.MessageId) : 0;
        if (maxId > 0)
            await UchatClientService.Instance.MarkChatReadAsync(chatId, maxId);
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

    public ChatWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            ShowSection(StartOnHome ? "Home" : "Chats");
            InitializeBadges();
            InitializeNotificationCenter();
            StartReminders();
            await UchatClientService.Instance.GetPrivacySettingsAsync();
            await LoadChatsAsync();
            ApplyBlockedUsersState();
        };
        UpdateThemeIcon();
        RefreshNotificationSoundIndicator();

        LocalSettings.WallpaperChanged += OnWallpaperChanged;
        ApplyChatWallpaper();

        PinnedChatsList.ItemsSource =
            new ObservableCollection<PinnedChat>();

        var client = UchatClientService.Instance;
        client.ChatCreated += OnChatCreated;
        client.NewMessage += OnNewMessage;
        client.MessageEdited += OnMessageEdited;
        client.MessageDeleted += OnMessageDeleted;
        client.ChatReadUpdated += OnChatReadUpdated;
        client.MessagePinned += OnMessagePinned;
        client.MessageReactionsUpdated += OnMessageReactionsUpdated;
        client.CommentAdded += OnCommentAdded;
        client.ServerNotice += OnServerNotice;
        client.ConnectionLost += OnConnectionLost;
        client.Reconnected += OnReconnected;
        client.GroupRenamed += OnGroupRenamed;
        client.MemberRoleUpdated += OnMemberRoleUpdated;
        client.TypingStatusReceived += OnTypingStatusReceived;
        client.ChatDeleted += OnChatDeleted;
        client.GroupRoleUpdated += OnGroupRoleUpdated;
        client.UserStatusChanged += OnUserStatusChanged;
        client.UserUsernameChanged += OnUserUsernameChanged;
        AvatarService.Instance.AvatarChanged += OnAvatarChanged;
        client.PrivacyChanged += OnPrivacyChanged;

        Closed += (_, _) =>
        {
            LocalSettings.WallpaperChanged -= OnWallpaperChanged;
            StopReminders();
            DisposeTypingTimers();
            client.ChatCreated -= OnChatCreated;
            client.NewMessage -= OnNewMessage;
            client.MessageEdited -= OnMessageEdited;
            client.MessageDeleted -= OnMessageDeleted;
            client.ChatReadUpdated -= OnChatReadUpdated;
            client.MessagePinned -= OnMessagePinned;
            client.MessageReactionsUpdated -= OnMessageReactionsUpdated;
            client.CommentAdded -= OnCommentAdded;
            client.ServerNotice -= OnServerNotice;
            client.ConnectionLost -= OnConnectionLost;
            client.Reconnected -= OnReconnected;
            client.GroupRenamed -= OnGroupRenamed;
            client.MemberRoleUpdated -= OnMemberRoleUpdated;
            client.TypingStatusReceived -= OnTypingStatusReceived;
            client.ChatDeleted -= OnChatDeleted;
            client.GroupRoleUpdated -= OnGroupRoleUpdated;
            client.UserStatusChanged -= OnUserStatusChanged;
            client.UserUsernameChanged -= OnUserUsernameChanged;
            AvatarService.Instance.AvatarChanged -= OnAvatarChanged;
            client.PrivacyChanged -= OnPrivacyChanged;
        };
    }

    private string? _loadedWallpaperPath;

    private void OnWallpaperChanged()
    {
        if (Dispatcher.CheckAccess())
            ApplyChatWallpaper(forceReload: true);
        else
            _ = Dispatcher.InvokeAsync(() => ApplyChatWallpaper(forceReload: true));
    }

    private void ApplyChatWallpaper(bool forceReload = false)
    {
        if (ChatWallpaperLayer == null || ChatWallpaperBrush == null || ChatWallpaperDimOverlay == null)
            return;

        var settings = LocalSettings.Current;
        string? path = settings.ChatWallpaperPath;

        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            ChatWallpaperDimOverlay.Opacity = Math.Clamp(settings.ChatWallpaperDimming, 0, 0.85);
            ChatWallpaperLayer.Visibility = Visibility.Visible;

            if (!forceReload &&
                string.Equals(_loadedWallpaperPath, path, StringComparison.OrdinalIgnoreCase) &&
                ChatWallpaperBrush.ImageSource != null)
            {
                return;
            }

            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.DecodePixelWidth = 1920;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();

                ChatWallpaperBrush.ImageSource = bitmap;
                _loadedWallpaperPath = path;
                return;
            }
            catch
            {
            }
        }

        _loadedWallpaperPath = null;
        ChatWallpaperBrush.ImageSource = null;
        ChatWallpaperLayer.Visibility = Visibility.Collapsed;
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

    private List<Wpf.Ui.Controls.Button>? _navButtons;
    private readonly Dictionary<string, UIElement> _sectionCache = new(StringComparer.Ordinal);

    private void CollectNavigationButtons(DependencyObject parent, List<Wpf.Ui.Controls.Button> result)
    {
        if (ReferenceEquals(parent, ChatsArea) ||
            ReferenceEquals(parent, SectionHost) ||
            ReferenceEquals(parent, ChatInformation))
        {
            return;
        }

        if (parent is Wpf.Ui.Controls.Button button &&
            button.Tag is string tag &&
            tag is "Home" or "Chats" or "Contacts" or "Schedule"
                or "Tasks" or "Files" or "Profile" or "Settings")
        {
            result.Add(button);
            return;
        }

        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
            CollectNavigationButtons(VisualTreeHelper.GetChild(parent, i), result);
    }

    private void UpdateNavigation(string section)
    {
        if (_navButtons == null)
        {
            _navButtons = [];
            CollectNavigationButtons(this, _navButtons);
        }

        foreach (var button in _navButtons)
        {
            string tag = button.Tag?.ToString() ?? "";
            bool active = tag == section;

            if (active)
            {
                button.SetResourceReference(
                    System.Windows.Controls.Control.BackgroundProperty,
                    "Brush900D30");

                button.Foreground = Brushes.White;

                if (tag == "Chats")
                {
                    ChatsBadge.Background = Brushes.White;
                    ChatsBadgeCount.SetResourceReference(
                        System.Windows.Controls.TextBlock.ForegroundProperty,
                        "Brush900D30");
                }
            }
            else
            {
                button.Background = Brushes.Transparent;

                button.SetResourceReference(
                    System.Windows.Controls.Control.ForegroundProperty,
                    "BrushFFF5F6");

                if (tag == "Chats")
                {
                    ChatsBadge.SetResourceReference(
                        System.Windows.Controls.Border.BackgroundProperty,
                        "BrushB51640");
                    ChatsBadgeCount.Foreground = Brushes.White;
                }
            }
        }
    }

    private UIElement? GetOrCreateSectionView(string section)
    {
        if (_sectionCache.TryGetValue(section, out var cached))
            return cached;

        UIElement? view = section switch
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

        if (view != null)
            _sectionCache[section] = view;

        return view;
    }

    private void ShowSection(string section)
    {
        bool isChats = section == "Chats";
        if (_navButtons != null &&
            string.Equals(currentSection, section, StringComparison.Ordinal) &&
            (isChats || SectionHost.Content != null))
        {
            return;
        }

        currentSection = section;
        SetBadge(section, false);
        UpdateNavigation(section);

        if (isChats && selectedChat is { UnreadCount: > 0 })
            _suppressAutoReadUntilUtc = DateTime.UtcNow.AddMilliseconds(250);

        ChatsArea.Visibility = isChats ? Visibility.Visible : Visibility.Collapsed;
        ChatInformation.Visibility = isChats ? Visibility.Visible : Visibility.Collapsed;
        SectionHost.Visibility = isChats ? Visibility.Collapsed : Visibility.Visible;

        if (!isChats)
            SectionHost.Content = GetOrCreateSectionView(section);

        if (isChats)
        {
            ApplyChatWallpaper();

            if (selectedChat is { UnreadCount: > 0 } activeChat)
            {
                MarkFirstUnreadMessage(activeChat, activeChat.UnreadCount);
                ScrollToUnreadOrEnd(activeChat);
            }
        }

        UpdateUnreadBadges();
    }

    private readonly System.Collections.Generic.List<ChatEntry> chats = new();

    private string currentChatFilter = "All";
    private string? pendingChatUsername;
    private ChatEntry? selectedChat;
    private ChatMessageItem? editingMessage;
    private ChatMessageItem? replyingToMessage;
    private System.Windows.Controls.ContextMenu? _activeMessageContextMenu;
    private bool isRefreshingChats;

    private async Task LoadChatAvatarAsync(ChatEntry chat, int versionHint = 0)
    {
        if (chat.Type != "Private" || chat.OtherUserId is not int uid)
        {
            chat.AvatarImage = null;
            return;
        }

        var img = await AvatarService.Instance.GetAvatarAsync(uid, versionHint);
        chat.AvatarImage = img;

        if (chat.IsPinned)
            RefreshPinnedChats();

        if (ReferenceEquals(chat, selectedChat))
        {
            ConversationAvatarBrush.ImageSource = img;
            InfoAvatarBrush.ImageSource = img;
        }
    }

    private void OnAvatarChanged(int userId) =>
        _ = Dispatcher.InvokeAsync(async () =>
        {
            var matching = chats
                .Where(c => c.Type == "Private" && c.OtherUserId == userId)
                .ToList();

            if (matching.Count == 0)
                return;

            var img = await AvatarService.Instance.GetAvatarAsync(userId);
            foreach (var chat in matching)
            {
                chat.AvatarImage = img;
                if (ReferenceEquals(chat, selectedChat))
                {
                    ConversationAvatarBrush.ImageSource = img;
                    InfoAvatarBrush.ImageSource = img;
                }
            }

            if (matching.Any(c => c.IsPinned))
                RefreshPinnedChats();
        });

    private void ShowError(string text)
    {
        var dialog = new NotificationWindow(text)
        {
            Owner = this
        };

        dialog.ShowDialog();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

}
