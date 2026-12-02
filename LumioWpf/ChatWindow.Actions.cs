using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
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

        item.Click += (_, _) => action();

        menu.Items.Add(item);
    }

    private void ChatOptions_Click(
        object sender, RoutedEventArgs e)
    {
        if (selectedChat == null ||
            sender is not FrameworkElement button)
            return;

        var chat = selectedChat;
        var menu = CreateActionMenu();

        AddMenuAction(menu,
            chat.IsPinned ? "Unpin chat" : "Pin chat",
            () =>
            {
                chat.IsPinned = !chat.IsPinned;
                RefreshChats();
                RefreshPinnedChats();
            });

        AddMenuAction(menu,
            chat.IsMuted
                ? "Unmute notifications"
                : "Mute notifications",
            () =>
{
    chat.IsMuted = !chat.IsMuted;
    RefreshChatInformation();
    RefreshChats();
    RefreshPinnedChats();
});

        AddMenuAction(menu, "Chat information", () =>
        {
            if (!isChatInfoExpanded)
                ToggleChatInfo_Click(button, e);
        });

        if (chat.Type != "Private")
        {
            AddMenuAction(menu, "Add member",
                () => ShowAddMemberDialog(chat));

            AddMenuAction(menu, "Rename group",
                () => ShowRenameDialog(chat));
        }
    AddMenuAction(menu, "Rename group",
        () => ShowRenameDialog(chat));

menu.Items.Add(new Separator());

AddMenuAction(menu, "Delete chat",
    () => ShowDeleteDialog(chat));

menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void SearchMessages_Click(
        object sender, RoutedEventArgs e)
    {
        if (selectedChat == null ||
            sender is not FrameworkElement button)
            return;

        var chat = selectedChat;

        var input = new TextBox
        {
            Width = 220,
            Height = 36,
            Margin = new Thickness(0, 0, 0, 8),
            FontSize = 15
        };

        input.SetResourceReference(
            Control.BackgroundProperty, "Brush381019");

        input.SetResourceReference(
            Control.ForegroundProperty, "BrushFFF5F6");

        var status = new TextBlock
        {
            Text = "Search messages",
            FontSize = 13
        };

        status.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushFFF5F6");

        var panel = new StackPanel();
        panel.Children.Add(input);
        panel.Children.Add(status);

        var border = new Border
        {
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Child = panel
        };

        border.SetResourceReference(
            Border.BackgroundProperty, "Brush26060D");

        border.SetResourceReference(
            Border.BorderBrushProperty, "Brush65303D");

        var popup = new Popup
        {
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            AllowsTransparency = true,
            StaysOpen = false,
            Child = border
        };

        var view = CollectionViewSource.GetDefaultView(chat.Messages);

        input.TextChanged += (_, _) =>
        {
            string query = input.Text.Trim();

            view.Filter = item =>
                item is ChatMessageItem message &&
                (query.Length == 0 ||
                 message.Text.Contains(
                     query, StringComparison.OrdinalIgnoreCase));

            int count = 0;

            foreach (var item in view)
                count++;

            status.Text = count == 1
    ? "1 message found"
    : $"{count} messages found";

if (MessagesList.Items.Count > 0)
    MessagesList.ScrollIntoView(MessagesList.Items[0]);
        };

        popup.Closed += (_, _) =>
        {
            view.Filter = null;
        };

        popup.IsOpen = true;
        input.Focus();
    }

    private void EmojiPicker_Click(
        object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement button)
            return;

        var emojis = new[]
        {
            "\U0001F600", "\U0001F602", "\U0001F60A",
            "\U0001F60D", "\U0001F60E", "\U0001F609",
            "\U0001F914", "\U0001F62D", "\U0001F970",
            "\U0001F44D", "\U0001F44E", "\U0001F44F",
            "\U0001F64C", "\U0001F525", "\u2764\uFE0F",
            "\U0001F389", "\u2728", "\U0001F4AF",
            "\U0001F4DA", "\U0001F393", "\U0001F4BB",
            "\u2705", "\U0001F680", "\U0001F4A1"
        };

        var grid = new UniformGrid { Columns = 6 };

        var border = new Border
        {
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Child = grid
        };

        border.SetResourceReference(
            Border.BackgroundProperty, "Brush26060D");

        border.SetResourceReference(
            Border.BorderBrushProperty, "Brush65303D");

        var popup = new Popup
        {
            PlacementTarget = button,
            Placement = PlacementMode.Top,
            AllowsTransparency = true,
            StaysOpen = false,
            Child = border
        };

        foreach (string emoji in emojis)
        {
            var item = new Button
            {
                Content = emoji,
                Width = 46,
                Height = 46,
                FontSize = 24,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Segoe UI Emoji"),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(2)
            };

            item.Click += (_, _) =>
            {
                int position = MessageInput.SelectionStart;

                MessageInput.SelectedText = emoji;

                MessageInput.SelectionStart =
                    position + emoji.Length;

                MessageInput.SelectionLength = 0;

                popup.IsOpen = false;
                MessageInput.Focus();
            };

            grid.Children.Add(item);
        }

        popup.IsOpen = true;
    }
}



