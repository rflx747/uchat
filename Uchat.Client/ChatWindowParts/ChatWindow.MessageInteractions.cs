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

}
