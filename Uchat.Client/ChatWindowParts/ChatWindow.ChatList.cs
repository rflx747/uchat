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

public partial class ChatWindow
{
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


}
