using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumioWpf
{
    public partial class ChatWindow
    {
        private bool IsChatAreaVisible() =>
            currentSection == "Chats" &&
            ChatsArea.Visibility == Visibility.Visible &&
            ConversationPanel.Visibility == Visibility.Visible &&
            MessagesList.IsVisible &&
            WindowState != WindowState.Minimized;

        private readonly Dictionary<int, int> _pendingUnreadDividers = new();
        private bool _isUserNearBottom = true;
        private bool _isProgrammaticScroll;
        private DateTime _suppressAutoReadUntilUtc = DateTime.MinValue;

        private void ClearUnreadDivider(ChatEntry? chat)
        {
            if (chat == null)
                return;

            foreach (var msg in chat.Messages)
            {
                if (msg.IsFirstUnread)
                    msg.IsFirstUnread = false;
            }

            if (chat.ChatId is int chatId)
                _pendingUnreadDividers.Remove(chatId);
        }

        private void PrepareUnreadDividerForChatOpen(ChatEntry chat)
        {
            ClearUnreadDivider(chat);

            if (chat.UnreadCount <= 0)
                return;

            if (chat.Messages.Count > 0)
            {
                MarkFirstUnreadMessage(chat, chat.UnreadCount);
            }
            else if (chat.ChatId is int chatId)
            {
                _pendingUnreadDividers[chatId] = chat.UnreadCount;
            }
        }

        private int ConsumeEffectiveUnreadCount(ChatEntry chat)
        {
            int count = chat.UnreadCount;

            if (chat.ChatId is int chatId && _pendingUnreadDividers.TryGetValue(chatId, out int pending))
            {
                _pendingUnreadDividers.Remove(chatId);
                if (pending > count)
                    count = pending;
            }

            return count;
        }

        private void MarkFirstUnreadMessage(ChatEntry chat, int unreadCount)
        {
            foreach (var msg in chat.Messages)
            {
                if (msg.IsFirstUnread)
                    msg.IsFirstUnread = false;
            }

            if (unreadCount <= 0 || chat.Messages.Count == 0)
                return;

            ChatMessageItem? firstUnread = null;
            int seenIncoming = 0;

            for (int i = chat.Messages.Count - 1; i >= 0; i--)
            {
                var msg = chat.Messages[i];
                if (msg.IsMine)
                    continue;

                firstUnread = msg;
                seenIncoming++;

                if (seenIncoming >= unreadCount)
                    break;
            }

            firstUnread ??= chat.Messages[0];
            firstUnread.IsFirstUnread = true;
        }

        private void ScrollMessagesToEnd()
        {
            if (!IsChatAreaVisible())
                return;

            _suppressAutoReadUntilUtc = DateTime.MinValue;

            if (selectedChat != null && selectedChat.UnreadCount > 0)
            {
                selectedChat.UnreadCount = 0;
                UpdateUnreadBadges();
                _ = MarkChatReadOnServerAsync(selectedChat);
            }

            UpdateScrollToBottomBadge();

            if (MessagesList.Items.Count == 0)
            {
                _isUserNearBottom = true;
                UpdateScrollToBottomButtonVisibility();
                return;
            }

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (MessagesList.Items.Count == 0)
                    return;

                _isProgrammaticScroll = true;
                try
                {
                    var sv = FindDescendant<ScrollViewer>(MessagesList);
                    if (sv != null)
                        sv.ScrollToEnd();
                    else
                        MessagesList.ScrollIntoView(MessagesList.Items[MessagesList.Items.Count - 1]);
                }
                finally
                {
                    _isProgrammaticScroll = false;
                }

                _isUserNearBottom = true;
                UpdateScrollToBottomBadge();
                UpdateScrollToBottomButtonVisibility();
            }));
        }

        private void ScrollToUnreadOrEnd(ChatEntry? chat)
        {
            if (chat == null)
            {
                ResetScrollToBottomState();
                return;
            }

            if (!IsChatAreaVisible())
            {
                UpdateScrollToBottomBadge();
                UpdateScrollToBottomButtonVisibility();
                return;
            }

            if (chat.Messages.Count == 0)
            {
                UpdateScrollToBottomBadge();
                UpdateScrollToBottomButtonVisibility();
                return;
            }

            var firstUnread = chat.Messages.FirstOrDefault(m => m.IsFirstUnread);
            if (firstUnread == null && chat.UnreadCount > 0)
            {
                MarkFirstUnreadMessage(chat, chat.UnreadCount);
                firstUnread = chat.Messages.FirstOrDefault(m => m.IsFirstUnread);
            }

            if (firstUnread == null)
            {
                ScrollMessagesToEnd();
                return;
            }

            var targetChat = chat;
            _suppressAutoReadUntilUtc = DateTime.UtcNow.AddMilliseconds(250);

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!IsChatAreaVisible() || !ReferenceEquals(selectedChat, targetChat) || MessagesList.Items.Count == 0)
                    return;

                _isProgrammaticScroll = true;
                try
                {
                    MessagesList.UpdateLayout();

                    var sv = FindDescendant<ScrollViewer>(MessagesList);
                    if (sv != null)
                    {
                        sv.ScrollToEnd();
                        MessagesList.UpdateLayout();
                    }

                    MessagesList.ScrollIntoView(firstUnread);
                    MessagesList.UpdateLayout();
                }
                finally
                {
                    _isProgrammaticScroll = false;
                }

                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (!IsChatAreaVisible() || !ReferenceEquals(selectedChat, targetChat))
                        return;

                    _suppressAutoReadUntilUtc = DateTime.MinValue;
                    SyncReadProgressFromViewport(targetChat, FindDescendant<ScrollViewer>(MessagesList), allowReadUpdate: true);
                }));
            }));
        }

        private void ResetScrollToBottomState()
        {
            _isUserNearBottom = true;
            _suppressAutoReadUntilUtc = DateTime.MinValue;
            UpdateScrollToBottomBadge();
            UpdateScrollToBottomButtonVisibility();
        }

        private void MessagesList_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_isProgrammaticScroll || !IsChatAreaVisible())
                return;

            if (selectedChat == null || MessagesList.Items.Count == 0)
            {
                ResetScrollToBottomState();
                return;
            }

            var sv = e.OriginalSource as ScrollViewer ?? FindDescendant<ScrollViewer>(MessagesList);
            if (sv == null)
                return;

            bool allowReadUpdate = DateTime.UtcNow >= _suppressAutoReadUntilUtc;
            SyncReadProgressFromViewport(selectedChat, sv, allowReadUpdate);
        }

        private void SyncReadProgressFromViewport(ChatEntry? chat, ScrollViewer? sv, bool allowReadUpdate)
        {
            if (chat == null || !ReferenceEquals(chat, selectedChat) || !IsChatAreaVisible())
                return;

            if (chat.Messages.Count == 0 || sv == null)
            {
                _isUserNearBottom = true;
                UpdateScrollToBottomBadge();
                UpdateScrollToBottomButtonVisibility();
                return;
            }

            if (sv.ExtentHeight <= 0 || sv.ViewportHeight <= 0)
            {
                UpdateScrollToBottomBadge();
                UpdateScrollToBottomButtonVisibility();
                return;
            }

            bool isItemScroll = sv.CanContentScroll
             && VirtualizingPanel.GetScrollUnit(MessagesList) == ScrollUnit.Item;
            double threshold = isItemScroll ? 0.5 : 20.0;
            double distanceFromBottom = sv.ExtentHeight - (sv.VerticalOffset + sv.ViewportHeight);
            bool isNearBottom = sv.ExtentHeight <= sv.ViewportHeight || distanceFromBottom <= threshold;
            _isUserNearBottom = isNearBottom;

            if (allowReadUpdate && chat.UnreadCount > 0)
            {
                int remaining;
                if (isNearBottom)
                {
                    remaining = 0;
                }
                else
                {
                    int lastVisibleIndex = GetLastVisibleMessageIndex(chat, sv);
                    remaining = lastVisibleIndex >= 0
                        ? Math.Min(chat.UnreadCount, CountIncomingAfterIndex(chat, lastVisibleIndex))
                        : chat.UnreadCount;
                }

                if (remaining < chat.UnreadCount)
                {
                    chat.UnreadCount = remaining;
                    UpdateUnreadBadges();

                    if (remaining == 0)
                        _ = MarkChatReadOnServerAsync(chat);
                }
            }

            UpdateScrollToBottomBadge();
            UpdateScrollToBottomButtonVisibility();
        }

        private int GetLastVisibleMessageIndex(ChatEntry chat, ScrollViewer sv)
        {
            if (chat.Messages.Count == 0)
                return -1;

            for (int i = chat.Messages.Count - 1; i >= 0; i--)
            {
                if (MessagesList.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container
                    && container.ActualHeight > 0
                    && MessagesList.IsAncestorOf(container))
                {
                    var topLeft = container.TransformToAncestor(MessagesList).Transform(new Point(0, 0));
                    if (topLeft.Y < MessagesList.ActualHeight - 16 && topLeft.Y + container.ActualHeight > 0)
                        return i;
                }
            }

            bool isItemScroll = sv.CanContentScroll
                && VirtualizingPanel.GetScrollUnit(MessagesList) == ScrollUnit.Item;
            if (isItemScroll)
            {
                int idx = (int)Math.Floor(sv.VerticalOffset + Math.Max(1.0, sv.ViewportHeight)) - 1;
                return Math.Clamp(idx, 0, chat.Messages.Count - 1);
            }

            return -1;
        }

        private static int CountIncomingAfterIndex(ChatEntry chat, int lastVisibleIndex)
        {
            int count = 0;
            for (int i = lastVisibleIndex + 1; i < chat.Messages.Count; i++)
            {
                if (!chat.Messages[i].IsMine)
                    count++;
            }

            return count;
        }

        private void ScrollToBottomButton_Click(object sender, RoutedEventArgs e)
        {
            ScrollMessagesToEnd();
        }

        private void UpdateScrollToBottomButtonVisibility()
        {
            if (ScrollToBottomContainer == null)
                return;

            bool show = selectedChat != null && MessagesList.Items.Count > 0 && !_isUserNearBottom;
            ScrollToBottomContainer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateScrollToBottomBadge()
        {
            if (ScrollToBottomBadge == null || ScrollToBottomBadgeText == null)
                return;

            int count = selectedChat?.UnreadCount ?? 0;
            if (count > 0)
            {
                ScrollToBottomBadgeText.Text = count > 99 ? "99+" : count.ToString();
                ScrollToBottomBadge.Visibility = Visibility.Visible;

                if (selectedChat?.IsMuted == true)
                    ScrollToBottomBadge.Background = MutedUnreadBadgeBrush;
                else
                    ScrollToBottomBadge.SetResourceReference(Border.BackgroundProperty, "BrushB51640");

            }
            else
            {
                ScrollToBottomBadgeText.Text = string.Empty;
                ScrollToBottomBadge.Visibility = Visibility.Collapsed;
            }
        }

        private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T match)
                    return match;

                var nested = FindDescendant<T>(child);
                if (nested != null)
                    return nested;
            }

            return null;
        }
    }
}
