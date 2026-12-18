using System.Threading.Tasks;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LumioWpf.Services;
using Uchat.Shared.Contracts;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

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

    private static readonly SolidColorBrush DangerBg = CreateFrozenBrush(176, 24, 58);
    private static readonly SolidColorBrush DangerBorder = CreateFrozenBrush(210, 45, 82);

    private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private System.Windows.Controls.Button CreateDialogButton(string title, bool primary = false, bool danger = false)
    {
        var button = new System.Windows.Controls.Button
        {
            Content = title,
            MinWidth = 100,
            Height = 36,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 0, 12, 0),
            FontSize = 14,
            Cursor = System.Windows.Input.Cursors.Hand
        };

        ApplyChatTheme(button);
        button.Style = (Style)FindResource("TaskActionButtonStyle");

        if (danger)
        {
            button.Background = DangerBg;
            button.Foreground = Brushes.White;
        }
        else if (primary)
        {
            button.SetResourceReference(Control.BackgroundProperty, "Brush900D30");
            button.Foreground = Brushes.White;
        }
        else
        {
            button.SetResourceReference(Control.BackgroundProperty, "Brush591426");
            button.SetResourceReference(Control.BorderBrushProperty, "Brush65303D");
            button.BorderThickness = new Thickness(1);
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
            Style = null,
            Width = 430,
            MinWidth = 0,
            MinHeight = 0,
            Height = double.NaN,
            MaxHeight = SystemParameters.WorkArea.Height - 60,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Content = border
        };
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

        if (InfoMembersText != null)
            InfoMembersText.Text = selectedChat?.Type switch
            {
                "Channel" => "Subscribers",
                "Study group" => "Students",
                _ => "Members"
            };

        InfoAvatar.Symbol = selectedChat?.Type switch
        {
            "Channel" =>
                Wpf.Ui.Controls.SymbolRegular.Megaphone24,
            "Study group" =>
                Wpf.Ui.Controls.SymbolRegular.HatGraduation24,
            "Regular group" =>
                Wpf.Ui.Controls.SymbolRegular.People24,
            _ => Wpf.Ui.Controls.SymbolRegular.Person24
        };
    }

    private void ShowRenameDialog(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        bool isChannel = chat.Type == "Channel";
        var dialog = CreateChatDialog(
            isChannel ? "Rename channel" : "Rename group",
            isChannel ? "Enter a new name for this channel." : "Enter a new name for this group.",
            out var panel);

        var input = new TextBox
        {
            Text = chat.Name,
            Height = 40,
            FontSize = 15,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 8)
        };

        ApplyChatTheme(input);
        panel.Children.Add(input);

        var errorText = new TextBlock
        {
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8)
        };
        errorText.SetResourceReference(TextBlock.ForegroundProperty, "BrushF04B70");
        panel.Children.Add(errorText);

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
        var delete = CreateDialogButton("Delete", danger: true);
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

    private static string GetRoleDisplayName(string? role, string chatType)
    {
        var isAdmin = string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase);
        if (chatType == "Study group")
            return isAdmin ? "Teacher" : "Student";
        if (chatType == "Channel")
            return isAdmin ? "Admin" : "Subscriber";
        return isAdmin ? "Admin" : "Member";
    }

    private Brush DialogBrush(string key, string fallbackHex)
    {
        if (TryFindResource(key) is Brush brush)
            return brush;

        var color = (Color)ColorConverter.ConvertFromString(fallbackHex);
        return new SolidColorBrush(color);
    }

    private void ShowDeleteMessageDialog(ChatEntry chat, ChatMessageItem message)
    {
        if (chat.ChatId is not int chatId || message.MessageId <= 0)
            return;

        var dialog = CreateChatDialog(
            "Delete message?",
            "Are you sure you want to delete this message?",
            out var panel);

        var warning = new TextBlock
        {
            Text = "This message will be permanently removed for everyone in the chat.",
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

        var delete = CreateDialogButton("Delete", danger: true);
        delete.Click += async (_, _) =>
        {
            delete.IsEnabled = false;
            var res = await UchatClientService.Instance.DeleteMessageAsync(chatId, message.MessageId);
            if (!res.Success)
            {
                delete.IsEnabled = true;
                ShowError(res.Error ?? "Failed to delete message.");
                return;
            }

            if (ReferenceEquals(editingMessage, message))
                CancelEdit();

            StopVoiceIfPlayingMessage(message.MessageId);
            chat.Messages.Remove(message);
            RemoveCachedImage(message.MessageId);
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(delete);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
    }

    private bool ConfirmBlockUserDialog(string username)
    {
        var dialog = CreateChatDialog(
            "Block user?",
            $"Are you sure you want to block {username}?",
            out var panel);

        var warning = new TextBlock
        {
            Text = "You won't see their private chat and their messages in groups will be hidden.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 20)
        };
        warning.SetResourceReference(TextBlock.ForegroundProperty, "BrushF04B70");
        panel.Children.Add(warning);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        bool confirmed = false;

        var cancel = CreateDialogButton("Cancel");
        cancel.IsCancel = true;

        var block = CreateDialogButton("Block", danger: true);
        block.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(block);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
        return confirmed;
    }

    private void ShowCompactToast(string message)
    {
        var textBlock = new TextBlock
        {
            Text = message,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        textBlock.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

        var border = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 8, 16, 8),
            VerticalAlignment = VerticalAlignment.Top,
            Child = textBlock
        };
        border.SetResourceReference(Border.BackgroundProperty, "Brush381019");
        border.SetResourceReference(Border.BorderBrushProperty, "BrushF04B70");

        var toast = new Window
        {
            Owner = this,
            Style = null,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            MinWidth = 0,
            MinHeight = 0,
            MaxWidth = 420,
            Width = double.NaN,
            Height = double.NaN,
            SizeToContent = SizeToContent.WidthAndHeight,
            ShowInTaskbar = false,
            ShowActivated = false,
            IsHitTestVisible = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = border
        };

        toast.Loaded += async (_, _) =>
        {
            var source = PresentationSource.FromVisual(this);
            var toDip = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var anchor = toDip.Transform(PointToScreen(new Point(ActualWidth / 2.0, 210)));

            toast.Left = anchor.X - toast.ActualWidth / 2.0;
            toast.Top = anchor.Y;

            await Task.Delay(2500);
            if (toast.IsLoaded)
                toast.Close();
        };

        toast.Show();
    }

}
