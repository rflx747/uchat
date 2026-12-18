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

    private async void NewChat_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new NewChatWindow { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        pendingChatUsername = dialog.Username;
        if (!await UchatClientService.Instance.CreateChatAsync(dialog.Username))
        {
            pendingChatUsername = null;
            ShowError("Not connected to the server.");
        }
    }

    public async Task StartChatWithUserAsync(string username)
    {
        ShowSection("Chats");

        var existing = chats.FirstOrDefault(c =>
            c.Type == "Private" &&
            string.Equals(c.Name, username, StringComparison.OrdinalIgnoreCase));

        if (existing != null)
        {
            if (existing.IsPinned)
                await OpenChatAsync(existing);
            else
                ChatList.SelectedItem = existing;
            return;
        }

        pendingChatUsername = username;
        if (!await UchatClientService.Instance.CreateChatAsync(username))
        {
            pendingChatUsername = null;
            ShowError("Not connected to the server.");
        }
    }

    private void OnChatCreated(ChatCreatedDto dto) =>
        Dispatcher.InvokeAsync(async () =>
        {
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            bool createdByMe = pendingChatUsername != null;

            if (chat == null)
            {
                chat = new ChatEntry
                {
                    Id = dto.ChatId,
                    ChatId = dto.ChatId,
                    Name = !string.IsNullOrWhiteSpace(dto.Title)
                        ? dto.Title
                        : (pendingChatUsername ?? $"Chat #{dto.ChatId}"),
                    Type = !dto.IsGroup
                        ? "Private"
                        : dto.IsChannel ? "Channel"
                        : dto.IsStudyGroup ? "Study group" : "Regular group",
                    Role = string.IsNullOrWhiteSpace(dto.Role) ? "Member" : dto.Role,
                    OtherUserId = dto.OtherUserId
                };
                chats.Insert(0, chat);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(dto.Title) &&
                    chat.Name.StartsWith("Chat #", StringComparison.Ordinal))
                {
                    chat.Name = dto.Title;
                }

                if (dto.OtherUserId.HasValue)
                    chat.OtherUserId = dto.OtherUserId;
            }

            pendingChatUsername = null;
            RefreshChats();
            _ = LoadChatAvatarAsync(chat, dto.AvatarVersion);

            if (createdByMe)
                ChatList.SelectedItem = chat;

            if (!dto.IsGroup && chat.OtherUserId is int partnerId)
            {
                var chatsRes = await UchatClientService.Instance.GetChatsAsync();
                var serverChat = chatsRes.Chats?.FirstOrDefault(c => c.Id == dto.ChatId);
                if (serverChat != null)
                {
                    chat.OtherUserId = serverChat.OtherUserId ?? partnerId;
                    chat.Status = serverChat.Status;
                    chat.IsOnline = serverChat.IsOnline;
                    _ = LoadChatAvatarAsync(chat, serverChat.AvatarVersion);
                    RefreshPinnedChats();
                    if (ReferenceEquals(chat, selectedChat))
                        UpdateConversationHeaderStatus();
                }
            }
        });

    private void OnNewMessage(NewMessageDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            ClearTypingUser(dto.ChatId, dto.Sender);

            var me = UchatClientService.Instance.CurrentUsername;
            bool isMine = string.Equals(dto.Sender, me, StringComparison.OrdinalIgnoreCase);

            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            if (chat == null)
            {
                chat = new ChatEntry
                {
                    ChatId = dto.ChatId,
                    Name = !isMine ? dto.Sender : $"Chat #{dto.ChatId}",
                    Type = "Private",
                    IsOnline = !isMine
                };
                chats.Insert(0, chat);
                RefreshDateSeparators(chat);
                RefreshChats();
            }

            if (!isMine && chat.Name.StartsWith("Chat #", StringComparison.Ordinal))
                chat.Name = dto.Sender;

            if (TryHandleIncomingThreadMessage(chat, dto, isMine, me))
                return;

            if (dto.MessageId > 0 && chat.Messages.Any(m => m.MessageId == dto.MessageId))
                return;

            if (!isMine && dto.MessageId > chat.OtherLastReadMessageId)
            {
                chat.OtherLastReadMessageId = dto.MessageId;
                foreach (var existing in chat.Messages)
                {
                    if (existing.IsMine && !existing.IsRead)
                        existing.IsRead = true;
                }
            }

            var item = new ChatMessageItem(
                dto.MessageId,
                dto.Sender,
                dto.Text,
                dto.SentAt.ToLocalTime(),
                isMine,
                dto.EditedAtUtc?.ToLocalTime(),
                dto.AttachmentName,
                dto.AttachmentSize,
                dto.IsMedia,
                dto.ReplyToMessageId,
                dto.ReplyToSender,
                dto.ReplyToText,
                dto.ForwardedFromSender,
                isMine && dto.MessageId > 0 && dto.MessageId <= chat.OtherLastReadMessageId,
                dto.Reactions,
                me,
                commentCount: dto.CommentCount,
                showCommentsButton: chat.Type == "Channel" && chat.CommentsEnabled);
            item.IsBlockedAuthor = !isMine && UchatClientService.Instance.IsUserBlocked(dto.Sender);
            chat.Messages.Add(item);

            var sentLocal = dto.SentAt.ToLocalTime();
            if (!chat.LastMessageAtLocal.HasValue || sentLocal >= chat.LastMessageAtLocal.Value)
                chat.LastMessageAtLocal = sentLocal;

            MoveChatToTop(chat);

            bool isChatVisible = ReferenceEquals(chat, selectedChat) && IsChatAreaVisible();

            if (isChatVisible)
            {
                if (isMine)
                {
                    ClearUnreadDivider(chat);
                    ScrollMessagesToEnd();
                }
                else if (_isUserNearBottom)
                {
                    ScrollMessagesToEnd();
                    if (dto.MessageId > 0)
                        _ = UchatClientService.Instance.MarkChatReadAsync(dto.ChatId, dto.MessageId);
                }
                else
                {
                    chat.UnreadCount++;
                    UpdateUnreadBadges();
                    UpdateScrollToBottomBadge();
                    UpdateScrollToBottomButtonVisibility();
                }
            }

            else if (!isMine && !UchatClientService.Instance.IsUserBlocked(dto.Sender))
            {
                chat.UnreadCount++;
                UpdateUnreadBadges();
                if (ReferenceEquals(chat, selectedChat))
                    UpdateScrollToBottomBadge();
            }

            if (!isMine && !(isChatVisible && IsActive) && !chat.IsMuted && !UchatClientService.Instance.IsUserBlocked(dto.Sender))
            {
                var settings = LocalSettings.Current;
                bool isPrivate = string.Equals(chat.Type, "Private", StringComparison.OrdinalIgnoreCase);

                bool allowNotice = isPrivate
                    ? settings.Messages && !(settings.Study && settings.MutePersonal)
                    : settings.Groups;

                if (allowNotice)
                {
                    string body;
                    if (!settings.Preview)
                    {
                        body = "New message";
                    }
                    else
                    {
                        body = string.IsNullOrWhiteSpace(dto.Text)
                            ? (string.IsNullOrWhiteSpace(dto.AttachmentName) ? "New message" : dto.AttachmentName)
                            : dto.Text.Trim();
                        if (body.Length > 80)
                            body = body[..80] + "...";
                    }

                    string from = isPrivate
                        ? dto.Sender
                        : $"{dto.Sender} ({chat.Name})";

                    ReminderService.ShowNotice(this, from, body, NotificationKind.Message);
                }
            }
        });

    private void OnMessageEdited(MessageEditedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            TryHandleThreadMessageEdited(dto);
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            var message = chat?.Messages.FirstOrDefault(m => m.MessageId == dto.MessageId);
            if (message == null)
                return;

            message.Text = dto.Text;
            message.EditedAt = dto.EditedAtUtc.ToLocalTime();
            if (chat != null)
            {
                int pinIdx = chat.PinnedMessages.FindIndex(p => p.MessageId == dto.MessageId);
                if (pinIdx >= 0)
                {
                    var oldPin = chat.PinnedMessages[pinIdx];
                    var newPreview = BuildClientMessagePreview(dto.Text, message.AttachmentName, message.IsMedia);
                    chat.PinnedMessages[pinIdx] = oldPin with { Preview = newPreview };
                    if (chat.PinnedMessageId == dto.MessageId)
                        chat.PinnedMessagePreview = newPreview;
                    if (ReferenceEquals(chat, selectedChat))
                        UpdatePinnedBanner();
                }
            }
        });

    private void OnMessageDeleted(MessageDeletedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            StopVoiceIfPlayingMessage(dto.MessageId);

            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);

            if (TryHandleThreadMessageDeleted(chat, dto))
                return;
            var message = chat?.Messages.FirstOrDefault(m => m.MessageId == dto.MessageId);
            if (message == null)
                return;

            if (ReferenceEquals(editingMessage, message))
                CancelEdit();

            if (ReferenceEquals(replyingToMessage, message))
                CancelReply();

            if (chat != null && chat.PinnedMessages.RemoveAll(p => p.MessageId == dto.MessageId) > 0)
            {
                var latest = chat.PinnedMessages.FirstOrDefault();
                chat.PinnedMessageId = latest?.MessageId;
                chat.PinnedMessageSender = latest?.Sender;
                chat.PinnedMessagePreview = latest?.Preview;
                if (chat.ActivePinnedIndex >= chat.PinnedMessages.Count)
                    chat.ActivePinnedIndex = 0;

                if (ReferenceEquals(chat, selectedChat))
                    UpdatePinnedBanner();
            }
            chat!.Messages.Remove(message);
            RefreshDateSeparators(chat);
        });

    private void OnChatReadUpdated(ChatReadUpdatedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            if (chat == null)
                return;

            if (dto.LastReadMessageId > chat.OtherLastReadMessageId)
                chat.OtherLastReadMessageId = dto.LastReadMessageId;

            foreach (var msg in chat.Messages)
            {
                if (msg.IsMine && msg.MessageId > 0 && msg.MessageId <= chat.OtherLastReadMessageId)
                    msg.IsRead = true;
            }
        });

    private void OnMessagePinned(MessagePinnedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            if (chat == null)
                return;

            chat.PinnedMessages.Clear();
            if (dto.PinnedMessages is { Count: > 0 })
            {
                chat.PinnedMessages.AddRange(dto.PinnedMessages);
            }
            else if (dto.PinnedMessageId.HasValue && !string.IsNullOrWhiteSpace(dto.PinnedPreview))
            {
                chat.PinnedMessages.Add(new PinnedMessageDto(
                    dto.PinnedMessageId.Value,
                    dto.PinnedSender ?? string.Empty,
                    dto.PinnedPreview,
                    DateTime.UtcNow));
            }

            chat.ActivePinnedIndex = 0;
            var latest = chat.PinnedMessages.FirstOrDefault();
            chat.PinnedMessageId = latest?.MessageId;
            chat.PinnedMessageSender = latest?.Sender;
            chat.PinnedMessagePreview = latest?.Preview;

            if (ReferenceEquals(chat, selectedChat))
                UpdatePinnedBanner();
        });

    private void OnMessageReactionsUpdated(MessageReactionsUpdatedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            TryHandleThreadReactionsUpdated(dto);
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            var message = chat?.Messages.FirstOrDefault(m => m.MessageId == dto.MessageId);
            if (message == null)
                return;

            message.SetReactions(dto.Reactions, UchatClientService.Instance.CurrentUsername);
        });

    private void MoveChatToTop(ChatEntry chat)
    {
        int index = chats.IndexOf(chat);
        if (index > 0)
        {
            chats.RemoveAt(index);
            chats.Insert(0, chat);
            RefreshChats();
        }
    }

    private void OnServerNotice(string text) =>
        Dispatcher.InvokeAsync(() =>
        {
            pendingChatUsername = null;
            ShowError(text);
        });

    private void OnConnectionLost() =>
        Dispatcher.InvokeAsync(() =>
        {
            ResetVoiceOnContextChange();
            MessagesList.Visibility = Visibility.Collapsed;
            ConversationPanel.IsEnabled = false;
            ReconnectOverlay.Visibility = Visibility.Visible;
        });

    private void OnReconnected() =>
        _ = Dispatcher.InvokeAsync(async () =>
        {
            ReconnectOverlay.Visibility = Visibility.Collapsed;
            MessagesList.Visibility = Visibility.Visible;
            ConversationPanel.IsEnabled = true;

            if (selectedChat is { ChatId: not null } chat)
            {
                try
                {
                    await SyncChatMessagesAsync(chat);
                }
                catch
                {
                }
            }
        });

    private void OnUserStatusChanged(UserStatusChangedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            bool anyChanged = false;
            foreach (var chat in chats)
            {
                if (chat.Type == "Private" &&
                    (chat.OtherUserId == dto.UserId ||
                     (!chat.OtherUserId.HasValue &&
                      string.Equals(chat.Name, dto.Username, StringComparison.OrdinalIgnoreCase))))
                {
                    if (!chat.OtherUserId.HasValue)
                    {
                        chat.OtherUserId = dto.UserId;
                        _ = LoadChatAvatarAsync(chat);
                    }

                    chat.Status = dto.Status;
                    chat.IsOnline = dto.IsOnline;
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                RefreshPinnedChats();
                if (selectedChat != null &&
                    selectedChat.Type == "Private" &&
                    selectedChat.OtherUserId == dto.UserId)
                {
                    UpdateConversationHeaderStatus();
                }
            }
        });

    private void OnUserUsernameChanged(UserUsernameChangedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            bool anyChanged = false;
            foreach (var chat in chats)
            {
                if (chat.Type == "Private" &&
                    (chat.OtherUserId == dto.UserId ||
                     (!chat.OtherUserId.HasValue &&
                      string.Equals(chat.Name, dto.OldUsername, StringComparison.OrdinalIgnoreCase))))
                {
                    if (!chat.OtherUserId.HasValue)
                        chat.OtherUserId = dto.UserId;

                    chat.Name = dto.NewUsername;
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                RefreshChats();
                RefreshPinnedChats();
            }
        });

    private const int MaxPinnedChats = 15;

    private async Task TogglePinAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        if (!chat.IsPinned && chats.Count(c => c.IsPinned) >= MaxPinnedChats)
        {
            ShowError($"You can pin up to {MaxPinnedChats} chats.");
            return;
        }

        var res = await UchatClientService.Instance.SetChatPinAsync(chatId, !chat.IsPinned);
        if (!res.Success)
        {
            ShowError(res.Error ?? "Failed to update pin state.");
            return;
        }

        chat.IsPinned = res.IsPinned;
        chat.PinnedAtUtc = res.PinnedAtUtc;
        RefreshChats();
        RefreshPinnedChats();
    }

    private void PinnedChatsScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is System.Windows.Controls.ScrollViewer sv)
        {
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta * 0.5);
            e.Handled = true;
        }
    }

    private async Task ToggleMuteAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        var res = await UchatClientService.Instance.SetChatMuteAsync(chatId, !chat.IsMuted);
        if (!res.Success)
        {
            ShowError(res.Error ?? "Failed to update notifications.");
            return;
        }

        chat.IsMuted = res.IsMuted;
        RefreshChatInformation();
        RefreshChats();
        UpdateUnreadBadges();
    }

    private void RemoveChatFromUi(int chatId)
    {
        var chat = chats.FirstOrDefault(c => c.ChatId == chatId);
        if (chat == null)
            return;

        var wasSelected = ReferenceEquals(chat, selectedChat);
        chats.Remove(chat);

        if (wasSelected)
        {
            CancelEdit();
            CancelReply();
            ClearAttachment();
            selectedChat = null;
            RestoreSelectedChatDraft();
            ShowConversation();
            RefreshChatInformation();
        }

        RefreshChats();
        RefreshPinnedChats();
        UpdateUnreadBadges();
    }

    private void OnGroupRenamed(GroupRenamedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            if (chat == null)
                return;

            chat.Name = dto.Title;
            RefreshChats();
            RefreshPinnedChats();

            if (ReferenceEquals(chat, selectedChat))
                RefreshChatInformation();
        });

    private void OnMemberRoleUpdated(MemberRoleUpdatedDto dto)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (dto.TargetUserId != UchatClientService.Instance.CurrentUserId)
                return;

            var chat = chats.FirstOrDefault(c => c.Id == dto.ChatId);
            if (chat is null)
                return;

            chat.Role = dto.Role;
            RefreshChats();
          if (ReferenceEquals(chat, selectedChat))
            {
                RefreshChatInformation();
                UpdateChannelInputState();
            }

            var roleLabel = GetRoleDisplayName(dto.Role, chat.Type);
            ShowCompactToast($"You are now {roleLabel} in {chat.Name}");
        });
    }

    private void OnChatDeleted(ChatDeletedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            if (selectedChat?.ChatId == dto.ChatId)
                ResetVoiceOnContextChange();

            RemoveChatFromUi(dto.ChatId);
        });

    private void OnGroupRoleUpdated(GroupRoleUpdatedDto dto)
    {
        Dispatcher.InvokeAsync(() =>
        {
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            if (chat == null)
                return;

            chat.Role = dto.Role;
            if (ReferenceEquals(chat, selectedChat))
            {
                RefreshChatInformation();
                UpdateChannelInputState();
            }
        });
    }

    private void ShowError(string text)
    {
        var dialog = new NotificationWindow(text)
        {
            Owner = this
        };

        dialog.ShowDialog();
    }

    private async void ChatList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (isRefreshingChats)
            return;

        await OpenChatAsync(ChatList.SelectedItem as ChatEntry);
    }

    private async Task OpenChatAsync(ChatEntry? chatEntry)
    {
        bool chatChanged = !ReferenceEquals(selectedChat, chatEntry);
        if (chatChanged)
        {
            SaveCurrentChatDraft();
            ClearUnreadDivider(selectedChat);
            ResetScrollToBottomState();
            StopTypingForCurrentChat();
            CloseCommentThread(restoreMainList: false);
            ClearAttachment();
            ResetVoiceOnContextChange();

            if (editingMessage != null)
            {
                editingMessage = null;
                EditMessageBanner.Visibility = Visibility.Collapsed;
            }
            CancelReply();
        }

        selectedChat = chatEntry;
        if (chatChanged && selectedChat != null)
            PrepareUnreadDividerForChatOpen(selectedChat);

        if (chatChanged)
            RestoreSelectedChatDraft();

        RefreshPinnedChats();
        ShowConversation();

        if (selectedChat?.ChatId is not null)
            await SyncChatMessagesAsync(selectedChat);
    }

    private async Task SyncChatMessagesAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        int? afterId = chat.IsHistoryLoaded && chat.Messages.Count > 0
            ? chat.Messages.Max(m => m.MessageId)
            : null;

        var res = await UchatClientService.Instance.GetMessagesAsync(chatId, afterId);
        if (!res.Success || res.Messages is null)
            return;

        bool initialLoad = !chat.IsHistoryLoaded;
        bool isSelected = ReferenceEquals(chat, selectedChat);

        if (initialLoad && isSelected)
            MessagesList.ItemsSource = null;

        try
        {
            if (initialLoad)
                chat.Messages.Clear();

            var existingIds = chat.Messages.Select(x => x.MessageId).ToHashSet();
            var me = UchatClientService.Instance.CurrentUsername;
            bool addedAny = false;

            foreach (var m in res.Messages)
            {
                if (!existingIds.Add(m.MessageId))
                    continue;

                bool isMine = string.Equals(m.Sender, me, StringComparison.OrdinalIgnoreCase);
                var item = new ChatMessageItem(
                    m.MessageId,
                    m.Sender,
                    m.Text,
                    m.SentAt.ToLocalTime(),
                    isMine,
                    m.EditedAtUtc?.ToLocalTime(),
                    m.AttachmentName,
                    m.AttachmentSize,
                    m.IsMedia,
                    m.ReplyToMessageId,
                    m.ReplyToSender,
                    m.ReplyToText,
                    m.ForwardedFromSender,
                    isMine && m.MessageId > 0 && m.MessageId <= chat.OtherLastReadMessageId,
                    m.Reactions,
                    me,
                    commentCount: m.CommentCount,
                    showCommentsButton: chat.Type == "Channel" && chat.CommentsEnabled);
                item.IsBlockedAuthor = !isMine && UchatClientService.Instance.IsUserBlocked(m.Sender);
                chat.Messages.Add(item);
                addedAny = true;
            }

            chat.IsHistoryLoaded = true;
            RefreshDateSeparators(chat);

            if (isSelected)
            {
                int unreadCount = ConsumeEffectiveUnreadCount(chat);
                if (unreadCount > 0)
                    MarkFirstUnreadMessage(chat, unreadCount);
            }

            if (initialLoad && isSelected)
                MessagesList.ItemsSource = chat.Messages;

            if (addedAny && isSelected)
                ScrollToUnreadOrEnd(chat);
        }
        finally
        {
            if (initialLoad && isSelected && MessagesList.ItemsSource == null)
                MessagesList.ItemsSource = chat.Messages;
        }
    }

    private void UpdateConversationHeaderStatus()
    {
        if (selectedChat == null)
        {
            ConversationOnlineDot.Visibility = Visibility.Collapsed;
            ConversationStatus.Text = string.Empty;
            return;
        }

        bool isPrivate = selectedChat.Type == "Private";
        if (selectedChat.ChatId is int activeChatId && TryGetTypingDisplayText(activeChatId, isPrivate, out var typingText))
        {
            ConversationOnlineDot.Visibility = Visibility.Collapsed;
            ConversationStatus.Text = typingText;
            ConversationStatus.Foreground = new SolidColorBrush(Color.FromRgb(60, 216, 118));
            return;
        }

        bool online = isPrivate && selectedChat.IsOnline;

        ConversationOnlineDot.Visibility = online
            ? Visibility.Visible
            : Visibility.Collapsed;

        ConversationStatus.Text = selectedChat.StatusText;

        if (online)
        {
            ConversationOnlineDot.Fill = StatusStyle.DotBrush(true, selectedChat.Status);
            ConversationStatus.Foreground = StatusStyle.DotBrush(true, selectedChat.Status);
        }
        else
        {
            ConversationStatus.SetResourceReference(
                System.Windows.Controls.Control.ForegroundProperty,
                "BrushC6A4AD");
        }
    }

    private void ShowConversation()
    {
        bool hasConversation = selectedChat?.ChatId != null;

        ChatInformationContent.DataContext = selectedChat;
        ChatInformationContent.IsEnabled = hasConversation;

        InfoAvatar.Symbol = selectedChat?.Type switch
     {
         "Channel" => SymbolRegular.Megaphone24,
         "Study group" => SymbolRegular.HatGraduation24,
         "Regular group" => SymbolRegular.People24,
         _ => SymbolRegular.Person24
     };

        ConversationAvatarBrush.ImageSource = selectedChat?.AvatarImage;
        InfoAvatarBrush.ImageSource = selectedChat?.AvatarImage;

        InfoMembers.Visibility =
            selectedChat != null && selectedChat.Type != "Private"
                ? Visibility.Visible
                : Visibility.Collapsed;

        if (InfoMembersText != null)
            InfoMembersText.Text = selectedChat?.Type switch
            {
                "Channel" => "Subscribers",
                "Study group" => "Students",
                _ => "Members"
            };

        InfoNotificationStatus.Text = selectedChat == null
            ? "Select a chat"
            : selectedChat.IsMuted
                ? "Muted"
                : "Enabled";

        NoChatPlaceholder.Visibility = hasConversation ? Visibility.Collapsed : Visibility.Visible;
        ConversationPanel.Visibility = hasConversation ? Visibility.Visible : Visibility.Collapsed;
        UpdatePinnedBanner();
        CloseMessageSearch();

        UpdateConversationHeaderStatus();
        UpdateChannelInputState();

        if (hasConversation)
            ApplyChatWallpaper();

        if (!hasConversation)
        {
            MessagesList.ItemsSource = null;
            return;
        }

        ConversationTitle.SetBinding(
            System.Windows.Controls.TextBlock.TextProperty,
            new System.Windows.Data.Binding(nameof(ChatEntry.Name)) { Source = selectedChat });

        MessagesList.ItemsSource = selectedChat!.Messages;
        ScrollToUnreadOrEnd(selectedChat);
        MessageInput.Focus();
    }

    private bool IsSelectedChatReadOnlyChannel =>
        !IsCommentThreadOpen
        && selectedChat != null
        && selectedChat.Type == "Channel"
        && !string.Equals(selectedChat.Role, "Admin", StringComparison.OrdinalIgnoreCase);

    private void UpdateChannelInputState()
    {
        if (MessageComposerGrid == null || ChannelReadOnlyBar == null)
            return;

        bool isPreview = !IsCommentThreadOpen && selectedChat?.IsPreview == true;
        bool readOnly = !isPreview && IsSelectedChatReadOnlyChannel;

        MessageComposerGrid.Visibility = (isPreview || readOnly) ? Visibility.Collapsed : Visibility.Visible;
        ChannelReadOnlyBar.Visibility = readOnly ? Visibility.Visible : Visibility.Collapsed;
        if (ChannelPreviewSubscribeBar != null)
            ChannelPreviewSubscribeBar.Visibility = isPreview ? Visibility.Visible : Visibility.Collapsed;

        if (isPreview || readOnly)
        {
            ClearAttachment();
            ResetVoiceOnContextChange();
            CancelReply();
        }
    }

    private void BeginEditMessage(ChatMessageItem message)
    {
        if (!message.IsMine || message.MessageId <= 0)
            return;

        ClearAttachment();
        SaveCurrentChatDraft();
        editingMessage = message;
        CancelReply();
        EditMessagePreview.Text = message.Text;
        EditMessageBanner.Visibility = Visibility.Visible;
        SetMessageInputText(message.Text);
        MessageInput.Focus();
    }

    private void CancelEdit()
    {
        if (editingMessage == null)
            return;

        editingMessage = null;
        EditMessageBanner.Visibility = Visibility.Collapsed;
        RestoreSelectedChatDraft();
    }

    private void CancelEdit_Click(object sender, RoutedEventArgs e)
    {
        CancelEdit();
        MessageInput.Focus();
    }

    private void MessageInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && editingMessage != null)
        {
            e.Handled = true;
            CancelEdit();
            return;
        }

        if (e.Key == Key.Escape && replyingToMessage != null)
        {
            e.Handled = true;
            CancelReply();
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SendMessage_Click(sender, e);
            return;
        }

        if (e.Key != Key.V || (Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return;

        if (selectedChat?.ChatId is null)
            return;

        if (System.Windows.Clipboard.ContainsImage())
        {
            try
            {
                var image = System.Windows.Clipboard.GetImage();
                if (image == null)
                    return;

                string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Lumio", "Clipboard");
                System.IO.Directory.CreateDirectory(dir);

                string filePath = System.IO.Path.Combine(dir, $"screenshot_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));

                using (var fs = System.IO.File.Create(filePath))
                    encoder.Save(fs);

                var info = new System.IO.FileInfo(filePath);
                if (info.Length > 10 * 1024 * 1024)
                {
                    ShowError("Screenshot exceeds 10 MB limit.");
                    return;
                }

                CancelEdit();
                selectedAttachmentPath = filePath;
                AttachmentFileName.Text = info.Name;
                AttachmentFileSize.Text = ChatMessageItem.FormatFileSize(info.Length);
                AttachmentBanner.Visibility = Visibility.Visible;
                e.Handled = true;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to paste image: {ex.Message}");
            }

            return;
        }

        if (System.Windows.Clipboard.ContainsFileDropList())
        {
            var files = System.Windows.Clipboard.GetFileDropList();
            if (files.Count == 1 && files[0] is string filePath && System.IO.File.Exists(filePath))
            {
                var info = new System.IO.FileInfo(filePath);
                if (info.Length == 0)
                {
                    ShowError("File is empty.");
                    e.Handled = true;
                    return;
                }
                if (info.Length > 10 * 1024 * 1024)
                {
                    ShowError("File size cannot exceed 10 MB.");
                    e.Handled = true;
                    return;
                }

                CancelEdit();
                selectedAttachmentPath = filePath;
                AttachmentFileName.Text = info.Name;
                AttachmentFileSize.Text = ChatMessageItem.FormatFileSize(info.Length);
                AttachmentBanner.Visibility = Visibility.Visible;
                e.Handled = true;
                return;
            }
        }

        if (System.Windows.Clipboard.ContainsText())
        {
            string pasted = System.Windows.Clipboard.GetText()
                .Replace("\r\n", " ")
                .Replace("\n", " ")
                .Replace("\r", " ");
            InsertTextIntoMessageInput(pasted);
            e.Handled = true;
        }
    }

    private void MessageInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && editingMessage != null)
        {
            e.Handled = true;
            CancelEdit();
            return;
        }

        if (e.Key == Key.Escape && replyingToMessage != null)
        {
            e.Handled = true;
            CancelReply();
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SendMessage_Click(sender, e);
        }
    }

    private async void SendMessage_Click(object sender, RoutedEventArgs e)
    {
        if (selectedChat?.ChatId is not int chatId)
            return;

        StopTypingForCurrentChat();

        string text = GetMessageInputText().Trim();

        if (!string.IsNullOrEmpty(selectedAttachmentPath))
        {
            var filePath = selectedAttachmentPath;
            if (!System.IO.File.Exists(filePath))
            {
                ClearAttachment();
                ShowError("Selected file no longer exists.");
                return;
            }

            try
            {
                byte[] bytes = await System.IO.File.ReadAllBytesAsync(filePath);
                if (bytes.Length > 10 * 1024 * 1024)
                {
                    ShowError("File size cannot exceed 10 MB.");
                    return;
                }

                string fileName = System.IO.Path.GetFileName(filePath);
                string base64 = Convert.ToBase64String(bytes);

                int? replyId = replyingToMessage?.MessageId;
                var fileRes = await UchatClientService.Instance.SendFileAsync(chatId, fileName, base64, text, replyId, ActiveThreadRootMessageId);
                if (!fileRes.Success)
                {
                    ShowError(fileRes.Error ?? "Failed to send file.");
                    return;
                }

                ClearAttachment();
                CancelReply();
                SetMessageInputText("");
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
            return;
        }

        if (editingMessage != null)
        {
            var target = editingMessage;
            if (text.Length == 0 && !target.HasAttachment)
                return;

            if (text == target.Text)
            {
                CancelEdit();
                return;
            }

            var res = await UchatClientService.Instance.EditMessageAsync(chatId, target.MessageId, text);
            if (!res.Success)
            {
                ShowError(res.Error ?? "Failed to edit message.");
                return;
            }

            target.Text = res.Text ?? text;
            if (res.EditedAtUtc.HasValue)
                target.EditedAt = res.EditedAtUtc.Value.ToLocalTime();

            CancelEdit();
            return;
        }

        if (text.Length == 0)
            return;

        int? replyToId = replyingToMessage?.MessageId;
        if (await UchatClientService.Instance.SendMessageAsync(chatId, text, replyToId, ActiveThreadRootMessageId))
        {
            CancelReply();
            SetMessageInputText("");
        }
        else
        {
            ShowError("Not connected to the server.");
        }
    }

    private void MessageContextMenu_Opening(object sender, System.Windows.Controls.ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement element ||
            element.DataContext is not ChatMessageItem message ||
            message.MessageId <= 0 ||
            element.ContextMenu is not System.Windows.Controls.ContextMenu menu)
        {
            e.Handled = true;
            return;
        }

        menu.DataContext = message;
        _activeMessageContextMenu = menu;

        bool readOnlyChannel = IsSelectedChatReadOnlyChannel;
        bool inThread = IsCommentThreadOpen;
        bool isChannelAdmin = selectedChat != null
            && string.Equals(selectedChat.Role, "Admin", StringComparison.OrdinalIgnoreCase);

        foreach (var item in menu.Items.OfType<System.Windows.Controls.MenuItem>())
        {
            var tag = item.Tag as string;
            if (tag == "Edit")
                item.Visibility = message.IsMine ? Visibility.Visible : Visibility.Collapsed;
            else if (tag == "Delete")
                item.Visibility = (message.IsMine || (inThread && isChannelAdmin))
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            else if (tag == "Reply" || string.Equals(item.Header as string, "Reply", StringComparison.OrdinalIgnoreCase))
                item.Visibility = readOnlyChannel ? Visibility.Collapsed : Visibility.Visible;
            else if (tag == "Pin")
            {
                item.Visibility = (inThread || readOnlyChannel) ? Visibility.Collapsed : Visibility.Visible;
                item.Header = selectedChat?.PinnedMessages.Any(p => p.MessageId == message.MessageId) == true
                    ? "Unpin message"
                    : "Pin message";
            }
            else if (tag == "Block")
            {
                item.Visibility = !message.IsMine ? Visibility.Visible : Visibility.Collapsed;
                item.Header = UchatClientService.Instance.IsUserBlocked(message.Sender)
                    ? "Unblock user"
                    : "Block user";
            }
            else if (tag == "Copy")
            {
                item.Visibility = !string.IsNullOrWhiteSpace(message.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }
    }

    private static string BuildClientMessagePreview(string? text, string? attachmentName, bool isMedia)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            var singleLine = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return singleLine.Length > 80 ? singleLine[..80] + "..." : singleLine;
        }

        if (!string.IsNullOrWhiteSpace(attachmentName))
            return isMedia ? $"Photo: {attachmentName}" : $"File: {attachmentName}";

        return "Message";
    }

    private void ReplyMessage_Click(object sender, RoutedEventArgs e)
    {
        var message = GetMenuMessage(sender);
        if (message == null || message.MessageId <= 0)
            return;

        CancelEdit();
        replyingToMessage = message;
        ReplyBannerTitle.Text = $"Replying to {(message.IsMine ? "yourself" : message.Sender)}";
        ReplyBannerPreview.Text = BuildClientMessagePreview(message.Text, message.AttachmentName, message.IsMedia);
        ReplyMessageBanner.Visibility = Visibility.Visible;
        MessageInput.Focus();
    }

    private void CopyMessageText_Click(object sender, RoutedEventArgs e)
    {
        var message = GetMenuMessage(sender);
        if (message == null || string.IsNullOrWhiteSpace(message.Text))
            return;

        Clipboard.SetText(message.Text);
        ShowCompactToast("Copied to clipboard");
    }

    private void CancelReply()
    {
        replyingToMessage = null;
        if (ReplyMessageBanner != null)
            ReplyMessageBanner.Visibility = Visibility.Collapsed;
    }

    private void CancelReply_Click(object sender, RoutedEventArgs e)
    {
        CancelReply();
        MessageInput.Focus();
    }

    private async void ReplyQuote_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement el &&
            el.DataContext is ChatMessageItem message &&
            message.ReplyToMessageId is int targetId)
        {
            e.Handled = true;
            await ScrollToMessageAsync(targetId);
        }
    }

    private async void PinMessage_Click(object sender, RoutedEventArgs e)
    {
        var message = GetMenuMessage(sender);
        if (message == null || message.MessageId <= 0 || selectedChat?.ChatId is not int chatId)
            return;

        bool isAlreadyPinned = selectedChat.PinnedMessages.Any(p => p.MessageId == message.MessageId);
        var res = await UchatClientService.Instance.PinMessageAsync(chatId, message.MessageId, !isAlreadyPinned);
        if (!res.Success)
            ShowError(res.Error ?? "Failed to update pinned message.");
    }

    private void PinnedBanner_Click(object sender, MouseButtonEventArgs e)
    {
        if (selectedChat == null || selectedChat.PinnedMessages.Count == 0)
            return;

        e.Handled = true;
        if (selectedChat.ActivePinnedIndex < 0 || selectedChat.ActivePinnedIndex >= selectedChat.PinnedMessages.Count)
            selectedChat.ActivePinnedIndex = 0;

        var currentPin = selectedChat.PinnedMessages[selectedChat.ActivePinnedIndex];

        if (selectedChat.PinnedMessages.Count > 1)
        {
            selectedChat.ActivePinnedIndex = (selectedChat.ActivePinnedIndex + 1) % selectedChat.PinnedMessages.Count;
            UpdatePinnedBanner();
        }

        _ = ScrollToMessageAsync(currentPin.MessageId);
    }

    private async void UnpinBanner_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (selectedChat?.ChatId is not int chatId || selectedChat.PinnedMessages.Count == 0)
            return;

        int idx = Math.Clamp(selectedChat.ActivePinnedIndex, 0, selectedChat.PinnedMessages.Count - 1);
        var pin = selectedChat.PinnedMessages[idx];
        var res = await UchatClientService.Instance.PinMessageAsync(chatId, pin.MessageId, false);
        if (!res.Success)
            ShowError(res.Error ?? "Failed to unpin message.");
    }

    private async void PinnedListButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await ShowPinnedMessagesDialogAsync();
    }

    private void UpdatePinnedBanner()
    {
        if (PinnedMessageBanner == null)
            return;

        if (IsCommentThreadOpen)
        {
            PinnedMessageBanner.Visibility = Visibility.Collapsed;
            return;
        }

        if (selectedChat != null && selectedChat.PinnedMessages.Count > 0)
        {
            int count = selectedChat.PinnedMessages.Count;
            int idx = Math.Clamp(selectedChat.ActivePinnedIndex, 0, count - 1);
            selectedChat.ActivePinnedIndex = idx;
            var active = selectedChat.PinnedMessages[idx];

            string prefix = count > 1 ? $"Pinned {idx + 1}/{count}" : "Pinned";
            PinnedBannerTitle.Text = string.IsNullOrWhiteSpace(active.Sender)
                ? prefix
                : $"{prefix} · {active.Sender}";
            PinnedBannerPreview.Text = active.Preview;

            if (PinnedIndicators != null)
                PinnedIndicators.ItemsSource = Enumerable.Range(0, count).Select(i => i == idx).ToList();

            if (PinnedListButton != null)
                PinnedListButton.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;

            PinnedMessageBanner.Visibility = Visibility.Visible;
        }
        else
        {
            PinnedMessageBanner.Visibility = Visibility.Collapsed;
        }
    }

    private static string FormatDateSeparator(DateTime sentAt)
    {
        var date = sentAt.Date;
        var today = DateTime.Today;

        if (date == today)
            return "Today";
        if (date == today.AddDays(-1))
            return "Yesterday";

        return date.Year == today.Year
            ? date.ToString("MMMM d", System.Globalization.CultureInfo.InvariantCulture)
            : date.ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void RefreshDateSeparators(ChatEntry chat) =>
        RefreshDateSeparators(chat.Messages);

    private static void RefreshDateSeparators(IEnumerable<ChatMessageItem> messages)
    {
        DateTime? lastDate = null;
        foreach (var msg in messages)
        {
            var currentDate = msg.SentAt.Date;
            if (lastDate == null || currentDate != lastDate.Value)
            {
                msg.ShowDateSeparator = true;
                msg.DateSeparatorText = FormatDateSeparator(msg.SentAt);
                lastDate = currentDate;
            }
            else
            {
                msg.ShowDateSeparator = false;
            }
        }
    }

    private async void QuickReaction_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_activeMessageContextMenu != null)
            _activeMessageContextMenu.IsOpen = false;

        if (sender is not FrameworkElement el || el.Tag is not string emoji)
            return;

        var message = el.DataContext as ChatMessageItem
            ?? _activeMessageContextMenu?.DataContext as ChatMessageItem;

        if (message == null || message.MessageId <= 0 || selectedChat?.ChatId is not int chatId)
            return;

        var res = await UchatClientService.Instance.ToggleReactionAsync(chatId, message.MessageId, emoji);
        if (!res.Success)
            ShowError(res.Error ?? "Failed to update reaction.");
    }

    private async void ReactionPill_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement el ||
            el.DataContext is not ReactionChipItem chip ||
            selectedChat?.ChatId is not int chatId)
        {
            return;
        }

        var res = await UchatClientService.Instance.ToggleReactionAsync(chatId, chip.MessageId, chip.Emoji);
        if (!res.Success)
            ShowError(res.Error ?? "Failed to update reaction.");
    }

    private async void ForwardMessage_Click(object sender, RoutedEventArgs e)
    {
        var message = GetMenuMessage(sender);
        if (message == null || message.MessageId <= 0 || selectedChat?.ChatId is null)
            return;

        await ShowForwardMessageDialogAsync(message);
    }

    private int _highlightVersion;

    private async Task ScrollToMessageAsync(int messageId)
    {
        if (selectedChat == null)
            return;

        var activeMessages = IsCommentThreadOpen ? _activeThreadMessages : selectedChat.Messages;
        var target = activeMessages.FirstOrDefault(m => m.MessageId == messageId);
        if (target == null)
        {
            ShowCompactToast("Original message is not in this chat.");
            return;
        }

        foreach (var m in activeMessages)
        {
            if (m.IsHighlighted)
                m.IsHighlighted = false;
        }

        MessagesList.ScrollIntoView(target);
        MessagesList.UpdateLayout();

        if (MessagesList.ItemContainerGenerator.ContainerFromItem(target) is FrameworkElement container)
        {
            container.BringIntoView(new Rect(
                0,
                -100,
                Math.Max(1, container.ActualWidth),
                container.ActualHeight + 200));
        }

        int version = ++_highlightVersion;
        target.IsHighlighted = true;
        await Task.Delay(2600);

        if (_highlightVersion == version)
            target.IsHighlighted = false;
    }

    private static ChatMessageItem? GetMenuMessage(object sender)
    {
        if (sender is System.Windows.Controls.MenuItem item &&
            System.Windows.Controls.ItemsControl.ItemsControlFromItemContainer(item)
                is System.Windows.Controls.ContextMenu menu)
        {
            return menu.DataContext as ChatMessageItem;
        }

        return null;
    }

    private void EditMessage_Click(object sender, RoutedEventArgs e)
    {
        var message = GetMenuMessage(sender);
        if (message != null)
            BeginEditMessage(message);
    }

    private void DeleteMessage_Click(object sender, RoutedEventArgs e)
    {
        var message = GetMenuMessage(sender);
        if (message != null && selectedChat != null)
            ShowDeleteMessageDialog(selectedChat, message);
    }

    private async void CreateGroup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new CreateGroupWindow
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            var res = await UchatClientService.Instance.CreateGroupAsync(
            dialog.GroupName,
            dialog.IsStudyGroup,
            dialog.IsChannel,
            dialog.CommentsEnabled,
            dialog.IsPublic);

            if (!res.Success || res.Chat is null)
            {
                NotificationWindow.Show(this, res.Error ?? "Failed to create group.", "Error");
                return;
            }

            var newGroup = new ChatEntry
            {
                Id = res.Chat.Id,
                ChatId = res.Chat.Id,
                Name = res.Chat.Title,
                Type = res.Chat.IsChannel
                    ? "Channel"
                    : res.Chat.IsStudyGroup
                        ? "Study group"
                        : "Regular group",
                IsHistoryLoaded = true,
                Role = res.Chat.Role,
                CommentsEnabled = res.Chat.CommentsEnabled,
                IsPublic = res.Chat.IsPublic,
            };

            chats.Insert(0, newGroup);

            currentChatFilter = "All";
            ChatSearch.Text = "";
            RefreshChats();
            ChatList.SelectedItem = newGroup;
        }
    }

    private async Task LoadChatsAsync()
    {
        var res = await UchatClientService.Instance.GetChatsAsync();
        if (!res.Success || res.Chats is null)
            return;

        var existingById = chats
            .Where(c => c.ChatId.HasValue)
            .ToDictionary(c => c.ChatId!.Value);

        int? selectedChatId = selectedChat?.ChatId;

        chats.Clear();
        foreach (var c in res.Chats)
        {
            var entry = new ChatEntry
            {
                Id = c.Id,
                ChatId = c.Id,
                Name = c.Title,
                Type = !c.IsGroup
                    ? "Private"
                    : c.IsChannel ? "Channel"
                    : c.IsStudyGroup ? "Study group" : "Regular group",
                IsPinned = c.IsPinned,
                PinnedAtUtc = c.PinnedAtUtc,
                IsMuted = c.IsMuted,
                Role = c.Role,
                LastMessageAtLocal = c.LastMessageAtUtc?.ToLocalTime(),
                OtherUserId = c.OtherUserId,
                Status = c.Status,
                IsOnline = c.IsOnline,
                UnreadCount = c.UnreadCount,
                OtherLastReadMessageId = c.OtherLastReadMessageId,
                PinnedMessageId = c.PinnedMessageId,
                PinnedMessageSender = c.PinnedMessageSender,
                PinnedMessagePreview = c.PinnedMessagePreview,
                CommentsEnabled = c.CommentsEnabled,
                IsPublic = c.IsPublic,
            };

            if (c.PinnedMessages is { Count: > 0 })
            {
                entry.PinnedMessages.AddRange(c.PinnedMessages);
            }
            else if (c.PinnedMessageId.HasValue && !string.IsNullOrWhiteSpace(c.PinnedMessagePreview))
            {
                entry.PinnedMessages.Add(new PinnedMessageDto(
                    c.PinnedMessageId.Value,
                    c.PinnedMessageSender ?? string.Empty,
                    c.PinnedMessagePreview,
                    DateTime.UtcNow));
            }

            if (existingById.TryGetValue(c.Id, out var prev))
            {
                entry.DraftText = prev.DraftText;
                entry.TypingText = prev.TypingText;

                if (prev.IsHistoryLoaded)
                {
                    entry.IsHistoryLoaded = true;
                    foreach (var msg in prev.Messages)
                    {
                        if (msg.IsMine && msg.MessageId > 0 && msg.MessageId <= entry.OtherLastReadMessageId)
                            msg.IsRead = true;
                        entry.Messages.Add(msg);
                    }
                }
            }
            chats.Add(entry);
            _ = LoadChatAvatarAsync(entry, c.AvatarVersion);
        }

        if (selectedChatId.HasValue)
        {
            selectedChat = chats.FirstOrDefault(c => c.ChatId == selectedChatId.Value);
            if (selectedChat != null)
                ShowConversation();
        }

        RefreshChats();
        RefreshPinnedChats();
        UpdateUnreadBadges();
        UpdatePinnedBanner();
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

    private void UpdateChatFilterButtons()
    {
        if (ChatFilterGrid == null)
            return;

        foreach (var btn in ChatFilterGrid.Children.OfType<Wpf.Ui.Controls.Button>())
        {
            bool isActive = string.Equals(
                btn.Tag?.ToString(),
                currentChatFilter,
                StringComparison.OrdinalIgnoreCase);

            if (isActive)
            {
                btn.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "Brush900D30");
                btn.Foreground = Brushes.White;
            }
            else
            {
                btn.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                btn.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
            }
        }
    }

    private void RefreshChats()
    {
        if (ChatList == null || ChatSearch == null || EmptyChatsText == null)
            return;

        UpdateChatFilterButtons();

        var filtered = System.Linq.Enumerable.Where(chats, chat =>
            !chat.IsPinned &&
            (currentChatFilter == "All" ||
            (currentChatFilter == "Private" && chat.Type == "Private") ||
            (currentChatFilter == "Groups" && (chat.Type == "Regular group" || chat.Type == "Study group")) ||
            (currentChatFilter == "Channels" && chat.Type == "Channel"))
            &&
            chat.Name.Contains(
                ChatSearch.Text,
                StringComparison.OrdinalIgnoreCase));

        var result = System.Linq.Enumerable.ToList(filtered);

        isRefreshingChats = true;
        try
        {
            ChatList.ItemsSource = result;

            if (selectedChat != null && result.Contains(selectedChat))
                ChatList.SelectedItem = selectedChat;
        }
        finally
        {
            isRefreshingChats = false;
        }

        EmptyChatsText.Visibility = result.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void RefreshPinnedChats()
    {
        var pinned = new ObservableCollection<PinnedChat>();

        foreach (var chat in chats
                .Where(c => c.IsPinned)
                .OrderBy(c => c.PinnedAtUtc ?? DateTime.MaxValue))
        {
            var icon = chat.Type switch
            {
                "Channel" => SymbolRegular.Megaphone24,
                "Study group" => SymbolRegular.HatGraduation24,
                "Regular group" => SymbolRegular.People24,
                _ => SymbolRegular.Person24
            };

            pinned.Add(new PinnedChat(
             chat.Name,
             icon,
             chat.Type == "Private" && chat.IsOnline,
             unread: chat.UnreadCount,
             avatarImage: chat.AvatarImage,
             isMuted: chat.IsMuted)
            {
                Chat = chat,
                IsSelected = ReferenceEquals(chat, selectedChat),
                StatusBrush = chat.StatusBrush
            });
        }

        PinnedChatsList.ItemsSource = pinned;

        PinnedChatsPanel.Visibility = pinned.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ChatContextMenu_Opening(
        object sender,
        System.Windows.Controls.ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement container ||
            container.ContextMenu is not System.Windows.Controls.ContextMenu menu)
            return;

        ChatEntry? chat = container.DataContext switch
        {
            ChatEntry entry => entry,
            PinnedChat pinned => pinned.Chat,
            _ => null
        };

        if (chat == null)
            return;

        menu.PlacementTarget = container;
        menu.DataContext = chat;

        bool isGroup = chat.Type != "Private";
        bool isChannel = chat.Type == "Channel";
        bool isAdmin = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase);

        foreach (var entry in menu.Items)
        {
            if (entry is not System.Windows.Controls.MenuItem item)
                continue;

            string header = item.Header?.ToString() ?? "";

            if (header is "Rename group" or "Rename channel")
            {
                item.Header = isChannel ? "Rename channel" : "Rename group";
                item.Visibility = isGroup && isAdmin
                    ? Visibility.Visible
                    : Visibility.Collapsed;

                item.Click -= RenameGroup_Click;
                item.Click += RenameGroup_Click;
            }

            if (header == "Delete chat")
            {
                item.Visibility = !isGroup || isAdmin
                    ? Visibility.Visible
                    : Visibility.Collapsed;

                item.Click -= DeleteChat_Click;
                item.Click += DeleteChat_Click;
            }

            if (header == "Pin chat" || header == "Unpin chat")
            {
                item.Header = chat.IsPinned ? "Unpin chat" : "Pin chat";
                item.Click -= PinChat_Click;
                item.Click += PinChat_Click;
            }
            else if (header == "Mute notifications" ||
                     header == "Unmute notifications")
            {
                item.Header = chat.IsMuted
                    ? "Unmute notifications"
                    : "Mute notifications";

                if (item.Icon is Wpf.Ui.Controls.SymbolIcon muteIcon)
                {
                    muteIcon.Symbol = chat.IsMuted
                        ? Wpf.Ui.Controls.SymbolRegular.Alert24
                        : Wpf.Ui.Controls.SymbolRegular.AlertOff24;
                }

                item.Click -= MuteChat_Click;
                item.Click += MuteChat_Click;
            }
            else if (header == "Block user" || header == "Unblock user")
            {
                item.Visibility = !isGroup ? Visibility.Visible : Visibility.Collapsed;
                item.Header = UchatClientService.Instance.IsUserBlocked(chat.Name)
                    ? "Unblock user"
                    : "Block user";

                item.Click -= BlockChatUser_Click;
                item.Click += BlockChatUser_Click;
            }
        }
    }

    private ChatEntry? GetMenuChat(object sender)
    {
        if (sender is System.Windows.Controls.MenuItem item &&
            System.Windows.Controls.ItemsControl
                .ItemsControlFromItemContainer(item)
                is System.Windows.Controls.ContextMenu menu)
        {
            return menu.DataContext as ChatEntry;
        }

        return null;
    }

    private async void PinChat_Click(object sender, RoutedEventArgs e)
    {
        var chat = GetMenuChat(sender);
        if (chat == null)
            return;

        await TogglePinAsync(chat);
    }

    private async void MuteChat_Click(object sender, RoutedEventArgs e)
    {
        var chat = GetMenuChat(sender);
        if (chat == null)
            return;

        await ToggleMuteAsync(chat);
    }

    private async void PinnedChat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element &&
            element.DataContext is PinnedChat pinned &&
            pinned.Chat is ChatEntry chat)
        {
            isRefreshingChats = true;

            try
            {
                ChatList.SelectedItem = null;
            }
            finally
            {
                isRefreshingChats = false;
            }

            await OpenChatAsync(chat);
        }
    }

    private bool isChatInfoExpanded = true;

    private void ToggleChatInfo_Click(object sender, RoutedEventArgs e)
    {
        isChatInfoExpanded = !isChatInfoExpanded;

        ChatInformationColumn.Width = new GridLength(
            isChatInfoExpanded ? 260 : 48);

        ChatInformationContent.Visibility = isChatInfoExpanded
            ? Visibility.Visible
            : Visibility.Collapsed;

        ChatInfoArrow.Symbol = isChatInfoExpanded
            ? SymbolRegular.ChevronRight24
            : SymbolRegular.ChevronLeft24;

        ToggleChatInfoButton.ToolTip = isChatInfoExpanded
            ? "Collapse panel"
            : "Expand panel";
    }

    private void OpenUserProfile_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (selectedChat is null || selectedChat.OtherUserId is not int otherUserId)
            return;

        var profileWindow = new UserProfileWindow(otherUserId)
        {
            Owner = this
        };
        profileWindow.ShowDialog();
    }


    private string? selectedAttachmentPath;

    private void ClearAttachment()
    {
        selectedAttachmentPath = null;
        if (AttachmentFileName != null)
            AttachmentFileName.Text = string.Empty;
        if (AttachmentFileSize != null)
            AttachmentFileSize.Text = string.Empty;
        if (AttachmentBanner != null)
            AttachmentBanner.Visibility = Visibility.Collapsed;
    }

    private void RemoveAttachment_Click(object sender, RoutedEventArgs e)
    {
        ClearAttachment();
        MessageInput.Focus();
    }

    private void AttachFile_Click(object sender, RoutedEventArgs e)
    {
        if (selectedChat?.ChatId is not int)
            return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Attach file",
            Filter = "All files (*.*)|*.*",
            Multiselect = false,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            var info = new System.IO.FileInfo(dialog.FileName);
            if (info.Length == 0)
            {
                ShowError("Selected file is empty.");
                return;
            }

            if (info.Length > 10 * 1024 * 1024)
            {
                ShowError("File size cannot exceed 10 MB.");
                return;
            }

            CancelEdit();
            selectedAttachmentPath = dialog.FileName;
            AttachmentFileName.Text = info.Name;
            AttachmentFileSize.Text = ChatMessageItem.FormatFileSize(info.Length);
            AttachmentBanner.Visibility = Visibility.Visible;
            MessageInput.Focus();
        }
    }

    private async void MessageAttachment_Click(object sender, MouseButtonEventArgs e)
    {
        if (selectedChat?.ChatId is int chatId &&
            sender is FrameworkElement element &&
            element.DataContext is ChatMessageItem message &&
            message.HasAttachment &&
            message.MessageId > 0)
        {
            e.Handled = true;
            await OpenAttachmentAsync(chatId, message.MessageId, message.AttachmentName!);
        }
    }

    private void InlineImageCard_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is ChatMessageItem message)
        {
            if (!LocalSettings.Current.AutoDownloadMedia && !message.HasInlineImage)
            {
                message.InlineImageFailed = true;
                message.IsImageLoading = false;
                return;
            }

            _ = EnsureInlineImageLoadedAsync(message);
        }
    }

    private void InlineImageCard_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is ChatMessageItem message)
        {
            if (!LocalSettings.Current.AutoDownloadMedia && !message.HasInlineImage)
            {
                message.InlineImageFailed = true;
                message.IsImageLoading = false;
                return;
            }

            _ = EnsureInlineImageLoadedAsync(message);
        }
    }

    private async Task OpenAttachmentAsync(int chatId, int messageId, string fileName)
    {
        if (IsImageFile(fileName))
        {
            await ShowImagePreviewAsync(chatId, messageId, fileName);
            return;
        }

        string cachedPath = GetCachedDownloadPath(messageId, fileName);
        if (System.IO.File.Exists(cachedPath))
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = cachedPath,
                    UseShellExecute = true
                });
                return;
            }
            catch
            {
            }
        }

        var res = await UchatClientService.Instance.DownloadFileAsync(chatId, messageId);
        if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
        {
            ShowError(res.Error ?? "Failed to download file.");
            return;
        }

        try
        {
            byte[] bytes = Convert.FromBase64String(res.Base64Data);
            string downloadsDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Lumio",
                "Downloads");
            System.IO.Directory.CreateDirectory(downloadsDir);

            string safeName = System.IO.Path.GetFileName(res.FileName ?? fileName);
            string targetPath = System.IO.Path.Combine(downloadsDir, $"{messageId}_{safeName}");
            await System.IO.File.WriteAllBytesAsync(targetPath, bytes);

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = targetPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private async Task SaveAttachmentAsync(int chatId, int messageId, string fileName)
    {
        var res = await UchatClientService.Instance.DownloadFileAsync(chatId, messageId);
        if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
        {
            ShowError(res.Error ?? "Failed to download file.");
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save file",
            FileName = res.FileName ?? fileName,
            Filter = "All files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            byte[] bytes = Convert.FromBase64String(res.Base64Data);
            await System.IO.File.WriteAllBytesAsync(dialog.FileName, bytes);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

    private HashSet<int> _knownBlockedIds = new();

    private void OnPrivacyChanged() =>
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await HandlePrivacyUpdatedAsync();
        });

    private async Task HandlePrivacyUpdatedAsync()
    {
        var currentBlocked = UchatClientService.Instance.GetBlockedUsersSnapshot()
            .Select(u => u.UserId)
            .ToHashSet();

        bool anyUnblocked = _knownBlockedIds.Any(id => !currentBlocked.Contains(id));
        _knownBlockedIds = currentBlocked;

        ApplyBlockedUsersState();

        if (anyUnblocked)
            await RestoreUnblockedChatsAsync();
    }

    private void ApplyBlockedUsersState()
    {
        var client = UchatClientService.Instance;

        var toRemove = chats
            .Where(c => c.Type == "Private" &&
                        ((c.OtherUserId is int uid && client.IsUserBlocked(uid)) ||
                         client.IsUserBlocked(c.Name)))
            .Select(c => c.ChatId)
            .OfType<int>()
            .ToList();

        foreach (int chatId in toRemove)
        {
            if (selectedChat?.ChatId == chatId)
                ResetVoiceOnContextChange();

            RemoveChatFromUi(chatId);
        }

        foreach (var chat in chats)
        {
            foreach (var msg in chat.Messages)
            {
                msg.IsBlockedAuthor = !msg.IsMine && client.IsUserBlocked(msg.Sender);
            }
        }

        ClearBlockedTypingUsers();
    }

    private async Task RestoreUnblockedChatsAsync()
    {
        var res = await UchatClientService.Instance.GetChatsAsync();
        if (!res.Success || res.Chats is null)
            return;

        foreach (var c in res.Chats)
        {
            if (chats.Any(existing => existing.ChatId == c.Id))
                continue;

            var entry = new ChatEntry
            {
                Id = c.Id,
                ChatId = c.Id,
                Name = c.Title,
                Type = !c.IsGroup
                    ? "Private"
                    : c.IsChannel ? "Channel"
                    : c.IsStudyGroup ? "Study group" : "Regular group",
                IsPinned = c.IsPinned,
                PinnedAtUtc = c.PinnedAtUtc,
                IsMuted = c.IsMuted,
                Role = c.Role,
                LastMessageAtLocal = c.LastMessageAtUtc?.ToLocalTime(),
                OtherUserId = c.OtherUserId,
                Status = c.Status,
                IsOnline = c.IsOnline,
                UnreadCount = c.UnreadCount,
                OtherLastReadMessageId = c.OtherLastReadMessageId,
                PinnedMessageId = c.PinnedMessageId,
                PinnedMessageSender = c.PinnedMessageSender,
                PinnedMessagePreview = c.PinnedMessagePreview
            };

            chats.Add(entry);
            _ = LoadChatAvatarAsync(entry, c.AvatarVersion);
        }

        RefreshChats();
        RefreshPinnedChats();
    }

    private async void BlockChatUser_Click(object sender, RoutedEventArgs e)
    {
        var chat = GetMenuChat(sender);
        if (chat is null || chat.Type != "Private")
            return;

        await ToggleBlockChatUserAsync(chat);
    }

    private async Task ToggleBlockChatUserAsync(ChatEntry chat)
    {
        var client = UchatClientService.Instance;
        if (client.IsUserBlocked(chat.Name))
        {
            var blocked = client.GetBlockedUsersSnapshot()
                .FirstOrDefault(u => string.Equals(u.Username, chat.Name, StringComparison.OrdinalIgnoreCase));
            if (blocked is not null)
                await client.UnblockUserAsync(blocked.UserId);
        }
        else
        {
            if (!ConfirmBlockUserDialog(chat.Name))
                return;

            await client.BlockUserAsync(chat.OtherUserId ?? 0, chat.Name);
        }
    }

    private async void BlockMessageAuthor_Click(object sender, RoutedEventArgs e)
    {
        var message = GetMenuMessage(sender);
        if (message is null || message.IsMine)
            return;

        var client = UchatClientService.Instance;
        if (client.IsUserBlocked(message.Sender))
        {
            var blocked = client.GetBlockedUsersSnapshot()
                .FirstOrDefault(u => string.Equals(u.Username, message.Sender, StringComparison.OrdinalIgnoreCase));
            if (blocked is not null)
                await client.UnblockUserAsync(blocked.UserId);
        }
        else
        {
            if (!ConfirmBlockUserDialog(message.Sender))
                return;

            await client.BlockUserAsync(username: message.Sender);
        }
    }

    private void RevealBlockedMessage_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is ChatMessageItem message)
            message.IsRevealed = true;
    }
}

public class PinnedChat
{
    public bool IsSelected { get; set; }

    public ChatEntry? Chat { get; set; }
    public Brush StatusBrush { get; init; } = StatusStyle.DotBrush(true, UserStatus.Online);
    public string Name { get; }
    public SymbolRegular Icon { get; }
    public Visibility Online { get; }
    public bool IsExpanded { get; }
    public string LastMessage { get; }
    public int Unread { get; }
    public bool IsMuted { get; }
    public Visibility UnreadVisibility => Unread > 0 ? Visibility.Visible : Visibility.Collapsed;
    public ImageSource? AvatarImage { get; }

    public PinnedChat(
        string name,
        SymbolRegular icon,
        bool online,
        bool isExpanded = false,
        string lastMessage = "",
        int unread = 0,
        ImageSource? avatarImage = null,
        bool isMuted = false)
    {
        Name = name;
        Icon = icon;
        Online = online
            ? Visibility.Visible
            : Visibility.Collapsed;

        IsExpanded = isExpanded;
        LastMessage = lastMessage;
        Unread = unread;
        AvatarImage = avatarImage;
        IsMuted = isMuted;
    }
}

public class ChatEntry : INotifyPropertyChanged
{
    private string name = "";
    private string type = "";
    private bool isOnline;
    private UserStatus status = UserStatus.Online;
    private int unreadCount;
    private bool isMuted;
    private ImageSource? avatarImage;
    private DateTime? lastMessageAtLocal;

    public int Id { get; set; }
    public int? ChatId { get; set; }
    public int? OtherUserId { get; set; }
    public bool IsHistoryLoaded { get; set; }
    public bool IsPinned { get; set; }
    public DateTime? PinnedAtUtc { get; set; }
    public string Role { get; set; } = "Member";
    public bool CommentsEnabled { get; set; } = true;
    public bool IsPublic { get; set; } = true;
    public bool IsPreview { get; set; }
    public int OtherLastReadMessageId { get; set; }
    public int? PinnedMessageId { get; set; }
    public string? PinnedMessageSender { get; set; }
    public string? PinnedMessagePreview { get; set; }
    public List<PinnedMessageDto> PinnedMessages { get; } = [];
    public int ActivePinnedIndex { get; set; }
    public string LastMessageTimeDisplay => FormatChatListTime(lastMessageAtLocal);


     public bool IsMuted
    {
        get => isMuted;
        set
        {
            if (isMuted == value)
                return;

            isMuted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMuted)));
        }
    }

    public ImageSource? AvatarImage
    {
        get => avatarImage;
        set
        {
            if (ReferenceEquals(avatarImage, value))
                return;

            avatarImage = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AvatarImage)));
        }
    }

    public DateTime? LastMessageAtLocal
    {
        get => lastMessageAtLocal;
        set
        {
            if (lastMessageAtLocal == value)
                return;

            lastMessageAtLocal = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastMessageAtLocal)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastMessageTimeDisplay)));
        }
    }

    private static string FormatChatListTime(DateTime? localTime)
    {
        if (!localTime.HasValue)
            return string.Empty;

        var dt = localTime.Value;
        var today = DateTime.Today;
        var msgDate = dt.Date;

        if (msgDate == today)
            return dt.ToString("HH:mm");

        if (msgDate >= today.AddDays(-6) && msgDate < today)
            return dt.ToString("ddd", System.Globalization.CultureInfo.InvariantCulture);

        return dt.ToString("dd.MM.yyyy");
    }

    public int UnreadCount
    {
        get => unreadCount;
        set
        {
            if (unreadCount == value)
                return;

            unreadCount = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UnreadCount)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasUnread)));
        }
    }

    public bool HasUnread => UnreadCount > 0;

    public string Name
    {
        get => name;
        set
        {
            if (name == value)
                return;

            name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
        }
    }

    public string Type
    {
        get => type;
        set
        {
            if (type == value)
                return;

            type = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Type)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OnlineVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SubtitleText)));
        }
    }

    public bool IsOnline
    {
        get => isOnline;
        set
        {
            if (isOnline == value)
                return;

            isOnline = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOnline)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OnlineVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBrush)));
        }
    }

    public UserStatus Status
    {
        get => status;
        set
        {
            if (status == value)
                return;

            status = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBrush)));
        }
    }

    public Brush StatusBrush => StatusStyle.DotBrush(IsOnline, Status);

    public Visibility OnlineVisibility =>
        Type == "Private" && IsOnline ? Visibility.Visible : Visibility.Collapsed;

    public string StatusText =>
        Type == "Private"
            ? StatusStyle.Label(IsOnline, Status)
            : Type;

    public ObservableCollection<ChatMessageItem> Messages { get; } = new();

    public string DisplayName => $"{Name} - {Type}";

    public event PropertyChangedEventHandler? PropertyChanged;
    private string _typingText = string.Empty;
    private string _draftText = string.Empty;

    public string TypingText
    {
        get => _typingText;
        set
        {
            var next = value ?? string.Empty;
            if (_typingText == next)
                return;

            _typingText = next;
            NotifySubtitleChanged();
        }
    }

    public string DraftText
    {
        get => _draftText;
        set
        {
            var next = value ?? string.Empty;
            if (_draftText == next)
                return;

            _draftText = next;
            NotifySubtitleChanged();
        }
    }

    public bool IsTypingActive => !string.IsNullOrEmpty(_typingText);

    public bool HasDraft => !IsTypingActive && !string.IsNullOrWhiteSpace(_draftText);

    public string SubtitleText
    {
        get
        {
            if (IsTypingActive)
                return _typingText;

            if (!string.IsNullOrWhiteSpace(_draftText))
            {
                var oneLine = _draftText.Replace("\r", " ").Replace("\n", " ").Trim();
                return $"Draft: {oneLine}";
            }

            return Type;
        }
    }

    private void NotifySubtitleChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TypingText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DraftText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTypingActive)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasDraft)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SubtitleText)));
    }
}

public class ChatMessageItem(
    int messageId,
    string sender,
    string text,
    DateTime sentAt,
    bool isMine,
    DateTime? editedAt = null,
    string? attachmentName = null,
    long? attachmentSize = null,
    bool isMedia = false,
    int? replyToMessageId = null,
    string? replyToSender = null,
    string? replyToText = null,
    string? forwardedFromSender = null,
    bool isRead = false,
    IEnumerable<ReactionSummaryDto>? initialReactions = null,
    string? currentUsername = null,
    int commentCount = 0,
    bool showCommentsButton = false) : INotifyPropertyChanged
{
    private static readonly HashSet<string> InlineImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"
    };

    private static readonly HashSet<string> InlineVideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v"
    };

    private string _text = text;
    private DateTime? _editedAt = editedAt;
    private System.Windows.Media.ImageSource? _inlineImage;
    private bool _isImageLoading;
    private bool _inlineImageFailed;

    public int MessageId { get; } = messageId;
    public string Sender { get; } = sender;
    public DateTime SentAt { get; } = sentAt;
    public bool IsMine { get; } = isMine;
    public string? AttachmentName { get; } = attachmentName;
    public long? AttachmentSize { get; } = attachmentSize;
    public bool IsMedia { get; } = isMedia;
    public bool HasAttachment => !string.IsNullOrEmpty(AttachmentName);
    public bool IsImageAttachment =>
        HasAttachment &&
        InlineImageExtensions.Contains(System.IO.Path.GetExtension(AttachmentName ?? string.Empty));
    public bool IsVideoAttachment =>
        HasAttachment &&
        InlineVideoExtensions.Contains(System.IO.Path.GetExtension(AttachmentName ?? string.Empty));
    public bool IsVisualMediaAttachment => IsImageAttachment || IsVideoAttachment;
    public bool IsVoiceAttachment =>
        HasAttachment &&
        !string.IsNullOrEmpty(AttachmentName) &&
        AttachmentName.StartsWith("voice_", StringComparison.OrdinalIgnoreCase) &&
        (AttachmentName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
         AttachmentName.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
         AttachmentName.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ||
         AttachmentName.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase));

    public bool IsFileAttachment => HasAttachment && !IsVisualMediaAttachment && !IsVoiceAttachment;

    private bool _isVoicePlaying;
    private bool _isVoiceLoading;
    private double _voiceProgress;
    private string? _voiceDurationText;

    public bool IsVoicePlaying
    {
        get => _isVoicePlaying;
        set
        {
            if (_isVoicePlaying == value) return;
            _isVoicePlaying = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVoicePlaying)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoicePlaySymbol)));
        }
    }

    public bool IsVoiceLoading
    {
        get => _isVoiceLoading;
        set
        {
            if (_isVoiceLoading == value) return;
            _isVoiceLoading = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVoiceLoading)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoicePlaySymbol)));
        }
    }

    public string VoicePlaySymbol => _isVoiceLoading ? "…" : (_isVoicePlaying ? "⏸" : "▶");

    public double VoiceProgress
    {
        get => _voiceProgress;
        set
        {
            if (Math.Abs(_voiceProgress - value) < 0.05) return;
            _voiceProgress = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoiceProgress)));
        }
    }

    public string DefaultVoiceDurationText => EstimateVoiceDuration(AttachmentSizeDisplay);

    public string VoiceDurationText
    {
        get => string.IsNullOrEmpty(_voiceDurationText) ? DefaultVoiceDurationText : _voiceDurationText;
        set
        {
            if (_voiceDurationText == value) return;
            _voiceDurationText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoiceDurationText)));
        }
    }

    private static string EstimateVoiceDuration(string? sizeText)
    {
        if (string.IsNullOrWhiteSpace(sizeText))
            return "0:00";

        var parts = sizeText.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return "0:00";

        string numPart = parts[0].Replace(',', '.');
        if (!double.TryParse(numPart,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double value))
        {
            return "0:00";
        }

        string unit = parts.Length > 1 ? parts[1].ToUpperInvariant() : "B";
        double bytes = unit switch
        {
            "MB" => value * 1024 * 1024,
            "KB" => value * 1024,
            _ => value
        };

        int totalSeconds = Math.Max(1, (int)Math.Round(Math.Max(0, bytes - 44) / 32000.0));
        return $"{totalSeconds / 60}:{totalSeconds % 60:D2}";
    }

    public string VideoExtensionBadge
    {
        get
        {
            string ext = System.IO.Path.GetExtension(AttachmentName ?? string.Empty).TrimStart('.').ToUpperInvariant();
            return string.IsNullOrEmpty(ext) ? "VIDEO" : ext;
        }
    }
    private bool _isRead = isRead;
    private bool _isHighlighted;

    private bool _isBlockedAuthor;
    private bool _isRevealed;

    public bool IsBlockedAuthor
    {
        get => _isBlockedAuthor;
        set
        {
            if (_isBlockedAuthor == value) return;
            _isBlockedAuthor = value;
            if (!value) _isRevealed = false;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBlockedAuthor)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHiddenBlocked)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsNormalContentVisible)));
        }
    }

    public bool IsRevealed
    {
        get => _isRevealed;
        set
        {
            if (_isRevealed == value) return;
            _isRevealed = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRevealed)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHiddenBlocked)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsNormalContentVisible)));
        }
    }

    public bool IsHiddenBlocked => _isBlockedAuthor && !_isRevealed;
    public bool IsNormalContentVisible => !_isBlockedAuthor || _isRevealed;

    public int? ReplyToMessageId { get; } = replyToMessageId;
    public string? ReplyToSender { get; } = replyToSender;
    public string? ReplyToText { get; } = replyToText;
    public bool HasReply => ReplyToMessageId.HasValue;

    public string? ForwardedFromSender { get; } = forwardedFromSender;
    public bool IsForwarded => !string.IsNullOrWhiteSpace(ForwardedFromSender);
    public string ForwardedDisplay => IsForwarded ? $"Forwarded from {ForwardedFromSender}" : string.Empty;

    public bool IsRead
    {
        get => _isRead;
        set
        {
            if (_isRead == value)
                return;

            _isRead = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRead)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReadStatusText)));
        }
    }

    public string ReadStatusText => _isRead ? "✓✓" : "✓";

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set
        {
            if (_isHighlighted == value)
                return;

            _isHighlighted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHighlighted)));
        }
    }
    public string AttachmentSizeDisplay =>
        AttachmentSize.HasValue ? FormatFileSize(AttachmentSize.Value) : string.Empty;

    public System.Windows.Media.ImageSource? InlineImage
    {
        get => _inlineImage;
        set
        {
            if (ReferenceEquals(_inlineImage, value))
                return;

            _inlineImage = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(InlineImage)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasInlineImage)));
        }
    }

    public bool HasInlineImage => _inlineImage != null;

    public bool IsImageLoading
    {
        get => _isImageLoading;
        set
        {
            if (_isImageLoading == value)
                return;

            _isImageLoading = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsImageLoading)));
        }
    }

    public bool InlineImageFailed
    {
        get => _inlineImageFailed;
        set
        {
            if (_inlineImageFailed == value)
                return;

            _inlineImageFailed = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(InlineImageFailed)));
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
                return;

            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
        }
    }

    public DateTime? EditedAt
    {
        get => _editedAt;
        set
        {
            if (_editedAt == value)
                return;

            _editedAt = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EditedAt)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEdited)));
        }
    }

    public bool IsEdited => _editedAt.HasValue;

    public string Display => HasAttachment
        ? (string.IsNullOrEmpty(Text)
            ? $"[{SentAt:HH:mm}] {(IsMine ? "You" : Sender)}: [File: {AttachmentName}]"
            : $"[{SentAt:HH:mm}] {(IsMine ? "You" : Sender)}: [File: {AttachmentName}] {Text}")
        : $"[{SentAt:HH:mm}] {(IsMine ? "You" : Sender)}: {Text}";

    public static string FormatFileSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:0.#} KB";
        return $"{bytes / (1024.0 * 1024.0):0.##} MB";
    }
    private bool _isFirstUnread;

    public bool IsFirstUnread
    {
        get => _isFirstUnread;
        set
        {
            if (_isFirstUnread == value)
                return;

            _isFirstUnread = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFirstUnread)));
        }
    }

    private bool _showDateSeparator;
    public bool ShowDateSeparator
    {
        get => _showDateSeparator;
        set
        {
            if (_showDateSeparator == value)
                return;
            _showDateSeparator = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowDateSeparator)));
        }
    }

    private string _dateSeparatorText = string.Empty;
    public string DateSeparatorText
    {
        get => _dateSeparatorText;
        set
        {
            if (_dateSeparatorText == value)
                return;
            _dateSeparatorText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DateSeparatorText)));
        }
    }

    public ObservableCollection<ReactionChipItem> Reactions { get; } =
        CreateReactionCollection(messageId, initialReactions, currentUsername);

    public bool HasReactions => Reactions.Count > 0;

    public void SetReactions(IEnumerable<ReactionSummaryDto>? reactions, string? currentUser)
    {
        Reactions.Clear();
        if (reactions != null)
        {
            foreach (var r in reactions)
            {
                bool mine = !string.IsNullOrEmpty(currentUser) &&
                            r.Usernames.Any(u => string.Equals(u, currentUser, StringComparison.OrdinalIgnoreCase));
                string tooltip = r.Usernames.Count > 0 ? string.Join(", ", r.Usernames) : r.Emoji;
                Reactions.Add(new ReactionChipItem(MessageId, r.Emoji, r.Count, mine, tooltip));
            }
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasReactions)));
    }

    private static ObservableCollection<ReactionChipItem> CreateReactionCollection(
        int msgId,
        IEnumerable<ReactionSummaryDto>? reactions,
        string? currentUser)
    {
        var list = new ObservableCollection<ReactionChipItem>();
        if (reactions != null)
        {
            foreach (var r in reactions)
            {
                bool mine = !string.IsNullOrEmpty(currentUser) &&
                            r.Usernames.Any(u => string.Equals(u, currentUser, StringComparison.OrdinalIgnoreCase));
                string tooltip = r.Usernames.Count > 0 ? string.Join(", ", r.Usernames) : r.Emoji;
                list.Add(new ReactionChipItem(msgId, r.Emoji, r.Count, mine, tooltip));
            }
        }
        return list;
    }

    private int _commentCount = commentCount;
    private bool _showCommentsButton = showCommentsButton;

    public int CommentCount
    {
        get => _commentCount;
        set
        {
            if (_commentCount == value)
                return;

            _commentCount = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommentCount)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommentsButtonText)));
        }
    }

    public bool ShowCommentsButton
    {
        get => _showCommentsButton;
        set
        {
            if (_showCommentsButton == value)
                return;

            _showCommentsButton = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowCommentsButton)));
        }
    }

    public string CommentsButtonText => _commentCount switch
    {
        <= 0 => "Leave a comment",
        1 => "1 comment",
        _ => $"{_commentCount} comments"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class ReactionChipItem(
    int messageId,
    string emoji,
    int count,
    bool isMineReacted,
    string tooltipText)
{
    public int MessageId { get; } = messageId;
    public string Emoji { get; } = emoji;
    public int Count { get; } = count;
    public bool IsMineReacted { get; } = isMineReacted;
    public string TooltipText { get; } = tooltipText;
}
