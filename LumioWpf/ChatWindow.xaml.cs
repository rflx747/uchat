using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using LumioWpf.Services;
using Uchat.Shared.Contracts;
using Wpf.Ui.Controls;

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
        Loaded += async (_, _) =>
        {
            UpdateNavigation(this, "Chats");
            await LoadChatsAsync();
        };
        UpdateThemeIcon();

        PinnedChatsList.ItemsSource =
            new ObservableCollection<PinnedChat>();

        var client = UchatClientService.Instance;
        client.ChatCreated += OnChatCreated;
        client.NewMessage += OnNewMessage;
        client.MessageEdited += OnMessageEdited;
        client.MessageDeleted += OnMessageDeleted;
        client.ServerNotice += OnServerNotice;
        client.ConnectionLost += OnConnectionLost;
        client.GroupRenamed += OnGroupRenamed;
        client.ChatDeleted += OnChatDeleted;

        Closed += (_, _) =>
        {
            client.ChatCreated -= OnChatCreated;
            client.NewMessage -= OnNewMessage;
            client.MessageEdited -= OnMessageEdited;
            client.MessageDeleted -= OnMessageDeleted;
            client.ServerNotice -= OnServerNotice;
            client.ConnectionLost -= OnConnectionLost;
            client.GroupRenamed -= OnGroupRenamed;
            client.ChatDeleted -= OnChatDeleted;
        };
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
    private string? pendingChatUsername;
    private ChatEntry? selectedChat;
    private ChatMessageItem? editingMessage;
    private bool isRefreshingChats;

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

    private void OnChatCreated(ChatCreatedDto dto) =>
        Dispatcher.InvokeAsync(() =>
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
                        : dto.IsStudyGroup ? "Study group" : "Regular group"
                };
                chats.Insert(0, chat);
            }
            else if (!string.IsNullOrWhiteSpace(dto.Title) &&
                    chat.Name.StartsWith("Chat #", StringComparison.Ordinal))
            {
                chat.Name = dto.Title;
            }

            pendingChatUsername = null;
            RefreshChats();

            if (createdByMe)
                ChatList.SelectedItem = chat;
        });

    private void OnNewMessage(NewMessageDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var me = UchatClientService.Instance.CurrentUsername;
            bool isMine = string.Equals(dto.Sender, me, StringComparison.OrdinalIgnoreCase);

            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            if (chat == null)
            {
                chat = new ChatEntry
                {
                    ChatId = dto.ChatId,
                    Name = !isMine ? dto.Sender : $"Chat #{dto.ChatId}",
                    Type = "Private"
                };
                chats.Insert(0, chat);
                RefreshChats();
            }

            if (!isMine && chat.Name.StartsWith("Chat #", StringComparison.Ordinal))
                chat.Name = dto.Sender;

            if (dto.MessageId > 0 && chat.Messages.Any(m => m.MessageId == dto.MessageId))
                return;

            chat.Messages.Add(new ChatMessageItem(
                dto.MessageId,
                dto.Sender,
                dto.Text,
                dto.SentAt.ToLocalTime(),
                isMine,
                dto.EditedAtUtc?.ToLocalTime()));

            MoveChatToTop(chat);

            if (ReferenceEquals(chat, selectedChat))
                ScrollMessagesToEnd();
        });

    private void OnMessageEdited(MessageEditedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            var message = chat?.Messages.FirstOrDefault(m => m.MessageId == dto.MessageId);
            if (message == null)
                return;

            message.Text = dto.Text;
            message.EditedAt = dto.EditedAtUtc.ToLocalTime();
        });

    private void OnMessageDeleted(MessageDeletedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            var message = chat?.Messages.FirstOrDefault(m => m.MessageId == dto.MessageId);
            if (message == null)
                return;

            if (ReferenceEquals(editingMessage, message))
                CancelEdit();

            chat!.Messages.Remove(message);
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
            ShowError("Connection to the server was lost. Restart the application to reconnect."));

    private async Task TogglePinAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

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
        RefreshPinnedChats();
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
            selectedChat = null;
            ShowConversation();
            RefreshChatInformation();
        }

        RefreshChats();
        RefreshPinnedChats();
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

    private void OnChatDeleted(ChatDeletedDto dto) =>
        Dispatcher.InvokeAsync(() => RemoveChatFromUi(dto.ChatId));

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
        if (!ReferenceEquals(selectedChat, chatEntry))
            CancelEdit();

        selectedChat = chatEntry;
        ShowConversation();
        if (selectedChat?.ChatId is int chatId && !selectedChat.IsHistoryLoaded)
        {
            var chat = selectedChat;
            var res = await UchatClientService.Instance.GetMessagesAsync(chatId);
            if (res.Success && res.Messages is not null)
            {
                var me = UchatClientService.Instance.CurrentUsername;
                chat.Messages.Clear();
                foreach (var m in res.Messages)
                {
                    bool isMine = string.Equals(m.Sender, me, StringComparison.OrdinalIgnoreCase);
                    chat.Messages.Add(new ChatMessageItem(
                        m.MessageId,
                        m.Sender,
                        m.Text,
                        m.SentAt.ToLocalTime(),
                        isMine,
                        m.EditedAtUtc?.ToLocalTime()));
                }
                chat.IsHistoryLoaded = true;

                if (ReferenceEquals(chat, selectedChat))
                    ScrollMessagesToEnd();
            }
        }
    }

    private void ShowConversation()
    {
        bool hasConversation = selectedChat?.ChatId != null;

        ChatInformationContent.DataContext = selectedChat;
        ChatInformationContent.IsEnabled = hasConversation;

        InfoAvatar.Symbol = selectedChat?.Type switch
        {
            "Study group" => SymbolRegular.HatGraduation24,
            "Regular group" => SymbolRegular.People24,
            _ => SymbolRegular.Person24
        };

        InfoMembers.Visibility =
            selectedChat != null && selectedChat.Type != "Private"
                ? Visibility.Visible
                : Visibility.Collapsed;

        InfoNotificationStatus.Text = selectedChat == null
            ? "Select a chat"
            : selectedChat.IsMuted
                ? "Muted"
                : "Enabled";

        NoChatPlaceholder.Visibility = hasConversation ? Visibility.Collapsed : Visibility.Visible;
        ConversationPanel.Visibility = hasConversation ? Visibility.Visible : Visibility.Collapsed;

        if (!hasConversation)
        {
            MessagesList.ItemsSource = null;
            return;
        }

        ConversationTitle.SetBinding(
            System.Windows.Controls.TextBlock.TextProperty,
            new System.Windows.Data.Binding(nameof(ChatEntry.Name)) { Source = selectedChat });

        MessagesList.ItemsSource = selectedChat!.Messages;
        ScrollMessagesToEnd();
        MessageInput.Focus();
    }

    private void ScrollMessagesToEnd()
    {
        if (MessagesList.Items.Count > 0)
            MessagesList.ScrollIntoView(MessagesList.Items[MessagesList.Items.Count - 1]);
    }

    private void BeginEditMessage(ChatMessageItem message)
    {
        if (!message.IsMine || message.MessageId <= 0)
            return;

        editingMessage = message;
        EditMessagePreview.Text = message.Text;
        EditMessageBanner.Visibility = Visibility.Visible;
        MessageInput.Text = message.Text;
        MessageInput.CaretIndex = MessageInput.Text.Length;
        MessageInput.Focus();
    }

    private void CancelEdit()
    {
        if (editingMessage == null)
            return;

        editingMessage = null;
        EditMessagePreview.Text = string.Empty;
        EditMessageBanner.Visibility = Visibility.Collapsed;
        MessageInput.Text = string.Empty;
    }

    private void CancelEdit_Click(object sender, RoutedEventArgs e)
    {
        CancelEdit();
        MessageInput.Focus();
    }

    private void MessageInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && editingMessage != null)
        {
            e.Handled = true;
            CancelEdit();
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

        string text = MessageInput.Text.Trim();
        if (text.Length == 0)
            return;

        if (editingMessage != null)
        {
            var target = editingMessage;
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

        if (await UchatClientService.Instance.SendMessageAsync(chatId, text))
            MessageInput.Text = "";
        else
            ShowError("Not connected to the server.");
    }

    private void MessageContextMenu_Opening(object sender, System.Windows.Controls.ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement element ||
            element.DataContext is not ChatMessageItem message ||
            !message.IsMine ||
            message.MessageId <= 0 ||
            element.ContextMenu is not System.Windows.Controls.ContextMenu menu)
        {
            e.Handled = true;
            return;
        }

        menu.DataContext = message;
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
                dialog.IsStudyGroup);

            if (!res.Success || res.Chat is null)
            {
                System.Windows.MessageBox.Show(
                    res.Error ?? "Failed to create group.",
                    "Error");
                return;
            }

            var newGroup = new ChatEntry
            {
                Id = res.Chat.Id,
                ChatId = res.Chat.Id,
                Name = res.Chat.Title,
                Type = res.Chat.IsStudyGroup
                    ? "Study group"
                    : "Regular group",
                IsHistoryLoaded = true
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

        chats.Clear();
        foreach (var c in res.Chats)
        {
            chats.Add(new ChatEntry
            {
                Id = c.Id,
                ChatId = c.Id,
                Name = c.Title,
                Type = !c.IsGroup
                    ? "Private"
                    : c.IsStudyGroup ? "Study group" : "Regular group",
                IsPinned = c.IsPinned,
                PinnedAtUtc = c.PinnedAtUtc,
                IsMuted = c.IsMuted
            });
        }

        RefreshChats();
        RefreshPinnedChats();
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
            !chat.IsPinned &&
            (currentChatFilter == "All" ||
             (currentChatFilter == "Private" && chat.Type == "Private") ||
             (currentChatFilter == "Groups" && chat.Type != "Private"))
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
                "Study group" => SymbolRegular.HatGraduation24,
                "Regular group" => SymbolRegular.People24,
                _ => SymbolRegular.Person24
            };

            pinned.Add(new PinnedChat(chat.Name, icon, false)
            {
                Chat = chat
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

        foreach (var entry in menu.Items)
        {
            if (entry is not System.Windows.Controls.MenuItem item)
                continue;

            string header = item.Header?.ToString() ?? "";

            if (header == "Rename group")
            {
                item.Visibility = chat.Type == "Private"
                    ? Visibility.Collapsed
                    : Visibility.Visible;

                item.Click -= RenameGroup_Click;
                item.Click += RenameGroup_Click;
            }

            if (header == "Delete chat")
            {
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

                item.Click -= MuteChat_Click;
                item.Click += MuteChat_Click;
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

    private string? selectedAttachmentPath;

    private void AttachFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Attach file",
            Filter = "All files (*.*)|*.*",
            Multiselect = false,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            selectedAttachmentPath = dialog.FileName;
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }
}

public class PinnedChat
{
    public ChatEntry? Chat { get; set; }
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

public class ChatEntry : INotifyPropertyChanged
{
    private string name = "";

    public int Id { get; set; }
    public int? ChatId { get; set; }
    public bool IsHistoryLoaded { get; set; }
    public bool IsPinned { get; set; }
    public DateTime? PinnedAtUtc { get; set; }
    public bool IsMuted { get; set; }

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

    public string Type { get; set; } = "";

    public ObservableCollection<ChatMessageItem> Messages { get; } = new();

    public string DisplayName => $"{Name} - {Type}";

    public event PropertyChangedEventHandler? PropertyChanged;
}

public class ChatMessageItem(
    int messageId,
    string sender,
    string text,
    DateTime sentAt,
    bool isMine,
    DateTime? editedAt = null) : INotifyPropertyChanged
{
    private string _text = text;
    private DateTime? _editedAt = editedAt;

    public int MessageId { get; } = messageId;
    public string Sender { get; } = sender;
    public DateTime SentAt { get; } = sentAt;
    public bool IsMine { get; } = isMine;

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

    public string Display => $"[{SentAt:HH:mm}] {(IsMine ? "You" : Sender)}: {Text}";

    public event PropertyChangedEventHandler? PropertyChanged;
}
