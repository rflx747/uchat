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
