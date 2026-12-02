using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LumioWpf.Services;

namespace LumioWpf;

public partial class ChatWindow
{
    private void ApplyChatTheme(Control control)
    {
        control.SetResourceReference(
            Control.BackgroundProperty, "Brush26060D");
        control.SetResourceReference(
            Control.ForegroundProperty, "BrushFFF5F6");
        control.SetResourceReference(
            Control.BorderBrushProperty, "Brush65303D");
    }

    private Button CreateDialogButton(string title, bool primary)
    {
        var button = new Button
        {
            Content = title,
            MinWidth = 110,
            Height = 38,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 0, 12, 0),
            FontSize = 14
        };

        ApplyChatTheme(button);

        if (primary)
        {
            button.SetResourceReference(
                Control.BackgroundProperty, "Brush900D30");
            button.Foreground = Brushes.White;
        }

        return button;
    }

    private Window CreateChatDialog(
        string title,
        string description,
        out StackPanel panel)
    {
        panel = new StackPanel();

        var heading = new TextBlock
        {
            Text = title,
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 12)
        };

        heading.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushFFF5F6");

        var subtitle = new TextBlock
        {
            Text = description,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 20)
        };

        subtitle.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushC6A4AD");

        panel.Children.Add(heading);
        panel.Children.Add(subtitle);

        var layout = new DockPanel
        {
            LastChildFill = true
        };

        var footer = new ContentControl();

        DockPanel.SetDock(footer, Dock.Bottom);

        layout.Children.Add(footer);
        layout.Children.Add(panel);

        var contentPanel = panel;
        contentPanel.Loaded += (_, _) =>
        {
            if (contentPanel.Children.Count == 0)
                return;

            var last = contentPanel.Children[contentPanel.Children.Count - 1];

            if (last is Button || last is StackPanel)
            {
                contentPanel.Children.Remove(last);
                footer.Content = last;
                footer.Margin = new Thickness(0, 16, 0, 0);
            }
        };

        var border = new Border
        {
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24),
            Child = layout
        };

        border.SetResourceReference(
            Border.BackgroundProperty, "Brush26060D");

        border.SetResourceReference(
            Border.BorderBrushProperty, "Brush65303D");

        return new Window
        {
            Owner = this,
            Title = title,
            Width = 430,
            Height = 320,
            WindowStartupLocation =
                WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Content = border
        };
    }

    private void ShowSharedContent(string section)
    {
        if (selectedChat == null)
            return;

        string description = section switch
        {
            "Members" => "Group members will appear here.",
            "Media" => "Shared photos and videos will appear here.",
            "Files" => "Shared documents will appear here.",
            "Links" => "Shared links will appear here.",
            _ => ""
        };

        var dialog = CreateChatDialog(
            section, selectedChat.Name, out var panel);

        var empty = new TextBlock
        {
            Text = description,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            FontSize = 15,
            Margin = new Thickness(0, 35, 0, 35)
        };

        empty.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushC6A4AD");

        panel.Children.Add(empty);

        var close = CreateDialogButton("Close", true);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.IsCancel = true;

        panel.Children.Add(close);
        dialog.ShowDialog();
    }

    private void SharedContent_Click(
        object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element &&
            element.Tag is string section)
        {
            ShowSharedContent(section);
        }
    }

    private async void ToggleNotifications_Click(object sender, RoutedEventArgs e)
    {
        if (selectedChat == null)
            return;

        await ToggleMuteAsync(selectedChat);
    }

    private void RefreshChatInformation()
    {
        if (ChatInformationContent == null)
            return;

        ChatInformationContent.DataContext = selectedChat;
        ChatInformationContent.IsEnabled = selectedChat != null;

        InfoNotificationStatus.Text = selectedChat == null
            ? "Select a chat"
            : selectedChat.IsMuted
                ? "Muted"
                : "Enabled (local)";

        InfoMembers.Visibility =
            selectedChat != null && selectedChat.Type != "Private"
                ? Visibility.Visible
                : Visibility.Collapsed;

        InfoAvatar.Symbol = selectedChat?.Type switch
        {
            "Study group" =>
                Wpf.Ui.Controls.SymbolRegular.HatGraduation24,
            "Regular group" =>
                Wpf.Ui.Controls.SymbolRegular.People24,
            _ => Wpf.Ui.Controls.SymbolRegular.Person24
        };
    }

    private void ShowRenameDialog(ChatEntry chat)
    {
        var dialog = CreateChatDialog(
            "Rename group",
            "Enter a new name for this group.",
            out var panel);

        var input = new TextBox
        {
            Text = chat.Name,
            Height = 40,
            FontSize = 15,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 20)
        };

        ApplyChatTheme(input);
        panel.Children.Add(input);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var save = CreateDialogButton("Save", true);
        save.IsDefault = true;

        void UpdateSaveState()
        {
            var text = input.Text.Trim();
            save.IsEnabled = text.Length > 0 && text.Length <= 60;
        }

        input.TextChanged += (_, _) => UpdateSaveState();
        UpdateSaveState();

        save.Click += async (_, _) =>
        {
            if (chat.ChatId is not int chatId)
                return;

            var newTitle = input.Text.Trim();
            if (string.IsNullOrWhiteSpace(newTitle))
                return;

            save.IsEnabled = false;
            var res = await UchatClientService.Instance.RenameGroupAsync(chatId, newTitle);
            if (!res.Success)
            {
                UpdateSaveState();
                ShowError(res.Error ?? "Failed to rename group.");
                return;
            }

            chat.Name = res.Title ?? newTitle;
            RefreshChats();
            RefreshPinnedChats();
            if (ReferenceEquals(chat, selectedChat))
                RefreshChatInformation();

            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);

        dialog.Loaded += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };

        dialog.ShowDialog();
    }

    private void ShowDeleteDialog(ChatEntry chat)
    {
        var dialog = CreateChatDialog(
            "Delete chat?",
            $"Are you sure you want to delete {chat.Name}?",
            out var panel);

        var warning = new TextBlock
        {
            Text = "Deleting a chat may permanently remove access to its conversation.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 24)
        };

        warning.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushF04B70");

        panel.Children.Add(warning);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;
        var delete = CreateDialogButton("Delete", true);
        delete.Click += async (_, _) =>
        {
            if (chat.ChatId is not int chatId)
                return;

            delete.IsEnabled = false;
            var res = await UchatClientService.Instance.DeleteChatAsync(chatId);
            if (!res.Success)
            {
                delete.IsEnabled = true;
                ShowError(res.Error ?? "Failed to delete chat.");
                return;
            }

            RemoveChatFromUi(chatId);
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(delete);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
    }

    private void RenameGroup_Click(
        object sender, RoutedEventArgs e)
    {
        var chat = GetMenuChat(sender);

        if (chat != null && chat.Type != "Private")
            ShowRenameDialog(chat);
    }

    private void DeleteChat_Click(
        object sender, RoutedEventArgs e)
    {
        var chat = GetMenuChat(sender);

        if (chat != null)
            ShowDeleteDialog(chat);
    }
}


