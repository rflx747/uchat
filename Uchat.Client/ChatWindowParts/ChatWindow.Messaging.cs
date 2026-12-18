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

}
