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

}
