using LumioWpf.Services;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace LumioWpf;

public partial class ChatWindow
{
    private ContextMenu CreateActionMenu()
    {
        var menu = new ContextMenu
        {
            MinWidth = 190,
            Padding = new Thickness(5),
            FontSize = 14,
            BorderThickness = new Thickness(1)
        };

        menu.SetResourceReference(
            Control.BackgroundProperty, "Brush26060D");

        menu.SetResourceReference(
            Control.ForegroundProperty, "BrushFFF5F6");

        menu.SetResourceReference(
            Control.BorderBrushProperty, "Brush65303D");

        return menu;
    }

    private void AddMenuAction(
        ContextMenu menu, string title, Action action)
    {
        var item = new MenuItem { Header = title };

        var symbol = title switch
        {
            "Pin chat" => Wpf.Ui.Controls.SymbolRegular.Pin24,
            "Unpin chat" => Wpf.Ui.Controls.SymbolRegular.Pin24,
            "Mute notifications" => Wpf.Ui.Controls.SymbolRegular.AlertOff24,
            "Unmute notifications" => Wpf.Ui.Controls.SymbolRegular.Alert24,
            "Rename group" => Wpf.Ui.Controls.SymbolRegular.Edit24,
            "Rename channel" => Wpf.Ui.Controls.SymbolRegular.Edit24,
            "Delete chat" => Wpf.Ui.Controls.SymbolRegular.Delete24,
            "Add members" => Wpf.Ui.Controls.SymbolRegular.PersonAdd24,
            "Add member" => Wpf.Ui.Controls.SymbolRegular.PersonAdd24,
            "Add subscribers" => Wpf.Ui.Controls.SymbolRegular.PersonAdd24,
            "Add subscriber" => Wpf.Ui.Controls.SymbolRegular.PersonAdd24,
            "Add students" => Wpf.Ui.Controls.SymbolRegular.PersonAdd24,
            "Add student" => Wpf.Ui.Controls.SymbolRegular.PersonAdd24,
            "Pinned messages" => Wpf.Ui.Controls.SymbolRegular.Pin24,
            "Create event" => Wpf.Ui.Controls.SymbolRegular.CalendarMonth24,
            "Create task" => Wpf.Ui.Controls.SymbolRegular.Edit24,
            "Export chat" => Wpf.Ui.Controls.SymbolRegular.Document24,
            "Leave group" => Wpf.Ui.Controls.SymbolRegular.Power24,
            "Leave channel" => Wpf.Ui.Controls.SymbolRegular.Power24,
            "Block user" => Wpf.Ui.Controls.SymbolRegular.PersonProhibited24,
            _ => Wpf.Ui.Controls.SymbolRegular.Chat24
        };

        var icon = new Wpf.Ui.Controls.SymbolIcon
        {
            Symbol = symbol,
            FontSize = 17
        };

        var brush = title is "Delete chat" or "Leave group" or "Leave channel" or "Block user"
            ? "BrushF04B70"
            : "BrushFFF5F6";

        icon.SetResourceReference(
            Control.ForegroundProperty, brush);

        item.SetResourceReference(
            Control.ForegroundProperty, brush);

        item.Icon = icon;

        item.Click += (_, _) => action();

        menu.Items.Add(item);
    }

    private void ChatOptions_Click(object sender, RoutedEventArgs e)
    {
        if (selectedChat == null ||
            selectedChat.IsPreview ||
            sender is not FrameworkElement button)
            return;

        var chat = selectedChat;
        var menu = CreateActionMenu();
        var isAdmin = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase);

        AddMenuAction(menu,
            chat.IsPinned ? "Unpin chat" : "Pin chat",
            () => _ = TogglePinAsync(chat));

        AddMenuAction(menu,
            chat.IsMuted ? "Unmute notifications" : "Mute notifications",
            () => _ = ToggleMuteAsync(chat));

        if (chat.Type != "Private" && isAdmin)
        {
            var addLabel = chat.Type switch
            {
                "Channel" => "Add subscribers",
                "Study group" => "Add students",
                _ => "Add members"
            };
            AddMenuAction(menu, addLabel, () => ShowAddMemberDialog(chat));
        }

       AddMenuAction(menu, "Pinned messages",
            () => _ = ShowPinnedMessagesDialogAsync(chat));

        bool isChannel = chat.Type == "Channel";

        if (!isChannel)
        {
            AddMenuAction(menu, "Create event",
                () => new AddEventWindow(DateTime.Today, chat.Type != "Private" ? chat.ChatId : null) { Owner = this }.ShowDialog());

            AddMenuAction(menu, "Create task",
                () => ShowChatFeatureDialog("Create task", chat));
        }

        AddMenuAction(menu, "Export chat",
            () => ExportChatHistory(chat));

        if (chat.Type != "Private")
        {
            if (isAdmin)
            {
                AddMenuAction(menu, isChannel ? "Rename channel" : "Rename group",
                    () => ShowRenameDialog(chat));
            }

            menu.Items.Add(new Separator());

            AddMenuAction(menu, isChannel ? "Leave channel" : "Leave group",
                () => ShowChatFeatureDialog("Leave group", chat));
        }

        if (chat.Type == "Private")
        {
            menu.Items.Add(new Separator());
            bool isBlocked = UchatClientService.Instance.IsUserBlocked(chat.Name);
            AddMenuAction(menu,
                isBlocked ? "Unblock user" : "Block user",
                () => _ = ToggleBlockChatUserAsync(chat));
        }

        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void ShowChatActionPreview(string title)
    {
       NotificationWindow.Show(this, "This feature is not available yet.", title);
    }

    private void ExportChatHistory(ChatEntry chat)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export chat",
            Filter = "Text files (*.txt)|*.txt",
            FileName = "Lumio-chat.txt"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        var lines = new System.Collections.Generic.List<string>();

        lines.Add(chat.Name);
        lines.Add("");

        foreach (var message in chat.Messages)
        {
            lines.Add(
                $"[{message.SentAt:dd.MM.yyyy HH:mm}] {message.Sender}: {message.Text}");
        }

        try
        {
            System.IO.File.WriteAllLines(
                dialog.FileName,
                lines,
                System.Text.Encoding.UTF8);
        }
        catch (Exception ex)
        {
            NotificationWindow.Show(this, ex.Message, "Export failed");
        }
    }

private readonly List<ChatMessageItem> _searchMatches = new();
    private int _searchMatchIndex = -1;

    private void SearchMessages_Click(
        object sender, RoutedEventArgs e)
    {
        if (selectedChat == null)
            return;

        if (MessageSearchBar.Visibility == Visibility.Visible)
        {
            CloseMessageSearch();
            MessageInput.Focus();
            return;
        }

        MessageSearchBar.Visibility = Visibility.Visible;
        MessageSearchInput.Focus();
        MessageSearchInput.SelectAll();
    }

    private void CloseMessageSearch()
    {
        if (MessageSearchBar == null)
            return;

        _searchMatches.Clear();
        _searchMatchIndex = -1;
        MessageSearchInput.Text = string.Empty;
        MessageSearchStatus.Text = string.Empty;
        UpdateSearchNavButtons(false);
        MessageSearchBar.Visibility = Visibility.Collapsed;
    }

    private void CloseMessageSearch_Click(object sender, RoutedEventArgs e)
    {
        CloseMessageSearch();
        MessageInput.Focus();
    }

    private void UpdateSearchNavButtons(bool enabled)
    {
        MessageSearchPrevButton.IsEnabled = enabled;
        MessageSearchNextButton.IsEnabled = enabled;
        double opacity = enabled ? 1.0 : 0.4;
        MessageSearchPrevButton.Opacity = opacity;
        MessageSearchNextButton.Opacity = opacity;
    }

    private void JumpToSearchMatch(int index)
    {
        if (_searchMatches.Count == 0)
            return;

        _searchMatchIndex = (index + _searchMatches.Count) % _searchMatches.Count;
        MessageSearchStatus.Text = $"{_searchMatchIndex + 1} / {_searchMatches.Count}";
        _ = ScrollToMessageAsync(_searchMatches[_searchMatchIndex].MessageId);
    }

    private void MessageSearchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        MessageSearchPlaceholder.Visibility = string.IsNullOrEmpty(MessageSearchInput.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (MessageSearchBar.Visibility != Visibility.Visible || selectedChat == null)
            return;

        string query = MessageSearchInput.Text.Trim();
        _searchMatches.Clear();
        _searchMatchIndex = -1;

        if (query.Length == 0)
        {
            MessageSearchStatus.Text = string.Empty;
            UpdateSearchNavButtons(false);
            return;
        }

        foreach (var message in selectedChat.Messages)
        {
            if (!string.IsNullOrEmpty(message.Text) &&
                message.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                _searchMatches.Add(message);
            }
        }

        if (_searchMatches.Count == 0)
        {
            MessageSearchStatus.Text = "No results";
            UpdateSearchNavButtons(false);
            return;
        }

        UpdateSearchNavButtons(_searchMatches.Count > 1);
        JumpToSearchMatch(_searchMatches.Count - 1);
    }

    private void MessageSearchPrev_Click(object sender, RoutedEventArgs e)
    {
        JumpToSearchMatch(_searchMatchIndex - 1);
    }

    private void MessageSearchNext_Click(object sender, RoutedEventArgs e)
    {
        JumpToSearchMatch(_searchMatchIndex + 1);
    }

    private void MessageSearchInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseMessageSearch();
            MessageInput.Focus();
            return;
        }

        if (e.Key == Key.Enter && _searchMatches.Count > 0)
        {
            e.Handled = true;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            JumpToSearchMatch(shift ? _searchMatchIndex + 1 : _searchMatchIndex - 1);
        }
    }

    private Popup? _emojiPopup;
    private DateTime _emojiPopupClosedOnButtonUtc = DateTime.MinValue;

    private void EmojiPicker_Click(
        object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement button)
            return;

        if (_emojiPopup is { IsOpen: true })
        {
            _emojiPopup.IsOpen = false;
            return;
        }

        if ((DateTime.UtcNow - _emojiPopupClosedOnButtonUtc).TotalMilliseconds < 350)
        {
            _emojiPopupClosedOnButtonUtc = DateTime.MinValue;
            return;
        }

        if (_emojiPopup == null)
        {
            var emojis = new[]
            {
                "\U0001F600", "\U0001F602", "\U0001F923", "\U0001F60A", "\U0001F60D", "\U0001F970",
                "\U0001F60E", "\U0001F609", "\U0001F914", "\U0001F62E", "\U0001F622", "\U0001F62D",
                "\U0001F621", "\U0001F92F", "\U0001F973", "\U0001F64F", "\U0001F44D", "\U0001F44E",
                "\U0001F44F", "\U0001F64C", "\U0001F4AA", "\U0001F525", "\u2764\uFE0F", "\U0001F494",
                "\U0001F389", "\u2728", "\U0001F4AF", "\u2705", "\u274C", "\U0001F680",
                "\U0001F4A1", "\U0001F4BB", "\U0001F4DA", "\U0001F393", "\U0001F3AE", "\u2615"
            };

            var grid = new UniformGrid
            {
                Columns = 6
            };

            var border = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8),
                Child = grid
            };

            border.SetResourceReference(Border.BackgroundProperty, "Brush26060D");
            border.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

            var popup = new Popup
            {
                PlacementTarget = button,
                Placement = PlacementMode.Top,
                VerticalOffset = -6,
                AllowsTransparency = true,
                StaysOpen = false,
                Child = border
            };

            popup.Closed += (_, _) =>
            {
                var pos = Mouse.GetPosition(button);
                bool overButton = pos.X >= 0 && pos.Y >= 0 &&
                                  pos.X <= button.ActualWidth && pos.Y <= button.ActualHeight;
                if (overButton && Mouse.LeftButton == MouseButtonState.Pressed)
                    _emojiPopupClosedOnButtonUtc = DateTime.UtcNow;
            };

            foreach (var emoji in emojis)
            {
                var emojiVisual = new Emoji.Wpf.TextBlock
                {
                    Text = emoji,
                    FontSize = 20,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                };

                var item = new Button
                {
                    Content = emojiVisual,
                    Width = 38,
                    Height = 38,
                    Padding = new Thickness(0),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Focusable = false
                };

                string selectedEmoji = emoji;
                item.Click += (_, _) =>
                {
                    InsertTextIntoMessageInput(selectedEmoji);
                    MessageInput.Focus();
                };

                grid.Children.Add(item);
            }

            _emojiPopup = popup;
        }

        _emojiPopup.PlacementTarget = button;
        _emojiPopup.IsOpen = true;
    }
}
