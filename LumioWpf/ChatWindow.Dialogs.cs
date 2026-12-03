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

    private static readonly Regex UrlRegex = new(
        @"(https?://[^\s<>""']+|www\.[^\s<>""']+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private void ShowSharedContent(string section)
    {
        if (selectedChat == null)
            return;

        switch (section)
        {
            case "Members":
                _ = ShowGroupMembersDialogAsync(selectedChat);
                break;

            case "Media":
                _ = ShowSharedAttachmentsDialogAsync(selectedChat, true);
                break;

            case "Files":
                _ = ShowSharedAttachmentsDialogAsync(selectedChat, false);
                break;

            case "Links":
                _ = ShowSharedLinksDialogAsync(selectedChat);
                break;
        }
    }

    private async Task EnsureChatHistoryLoadedAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId || chat.IsHistoryLoaded)
            return;

        var res = await UchatClientService.Instance.GetMessagesAsync(chatId);
        if (res.Success && res.Messages is not null)
        {
            var me = UchatClientService.Instance.CurrentUsername;
            chat.Messages.Clear();
            foreach (var m in res.Messages)
            {
                bool isMine = string.Equals(m.Sender, me, StringComparison.OrdinalIgnoreCase);
                chat.Messages.Add(new ChatMessageItem(
                    m.MessageId,
                    m.Sender,
                    m.Text,
                    m.SentAt.ToLocalTime(),
                    isMine,
                    m.EditedAtUtc?.ToLocalTime(),
                    m.AttachmentName,
                    m.AttachmentSize,
                    m.IsMedia));
            }
            chat.IsHistoryLoaded = true;
        }
    }

    private async Task ShowSharedAttachmentsDialogAsync(ChatEntry chat, bool mediaOnly)
    {
        if (chat.ChatId is not int chatId)
            return;

        await EnsureChatHistoryLoadedAsync(chat);

        string title = mediaOnly ? "Media" : "Files";
        string emptyText = mediaOnly ? "No shared media yet." : "No shared files yet.";

        var dialog = CreateChatDialog(title, chat.Name, out var panel);
        dialog.Width = 480;
        dialog.Height = 440;

        var items = chat.Messages
            .Where(m => m.HasAttachment && m.IsMedia == mediaOnly)
            .OrderByDescending(m => m.SentAt)
            .ToList();

        if (items.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = emptyText,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                FontSize = 15,
                Margin = new Thickness(0, 50, 0, 50)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
            panel.Children.Add(empty);
        }
        else
        {
            var list = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                MaxHeight = 250
            };

            foreach (var item in items)
            {
                var row = new Border
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    CornerRadius = new CornerRadius(8)
                };
                row.SetResourceReference(Border.BackgroundProperty, "Brush381019");

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var icon = new Wpf.Ui.Controls.SymbolIcon
                {
                    Symbol = mediaOnly
                        ? Wpf.Ui.Controls.SymbolRegular.Image24
                        : Wpf.Ui.Controls.SymbolRegular.Document24,
                    FontSize = 20,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                };
                icon.SetResourceReference(Control.ForegroundProperty, "BrushF04B70");
                Grid.SetColumn(icon, 0);

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nameBlock = new TextBlock
                {
                    Text = item.AttachmentName,
                    FontSize = 14,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                nameBlock.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

                var metaBlock = new TextBlock
                {
                    Text = $"{item.Sender} • {item.AttachmentSizeDisplay} • {item.SentAt:dd.MM HH:mm}",
                    FontSize = 11,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                metaBlock.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

                infoStack.Children.Add(nameBlock);
                infoStack.Children.Add(metaBlock);
                Grid.SetColumn(infoStack, 1);

                var actions = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };

                var openBtn = CreateDialogButton("Open", true);
                openBtn.MinWidth = 62;
                openBtn.Height = 30;
                openBtn.FontSize = 12;
                openBtn.Click += async (_, _) =>
                {
                    openBtn.IsEnabled = false;
                    try
                    {
                        await OpenAttachmentAsync(chatId, item.MessageId, item.AttachmentName!);
                    }
                    finally
                    {
                        openBtn.IsEnabled = true;
                    }
                };

                var saveBtn = CreateDialogButton("Save", false);
                saveBtn.MinWidth = 62;
                saveBtn.Height = 30;
                saveBtn.FontSize = 12;
                saveBtn.Click += async (_, _) =>
                {
                    saveBtn.IsEnabled = false;
                    try
                    {
                        await SaveAttachmentAsync(chatId, item.MessageId, item.AttachmentName!);
                    }
                    finally
                    {
                        saveBtn.IsEnabled = true;
                    }
                };

                actions.Children.Add(openBtn);
                actions.Children.Add(saveBtn);
                Grid.SetColumn(actions, 2);

                grid.Children.Add(icon);
                grid.Children.Add(infoStack);
                grid.Children.Add(actions);
                row.Child = grid;
                list.Items.Add(row);
            }

            panel.Children.Add(list);
        }

        var close = CreateDialogButton("Close", true);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.IsCancel = true;

        panel.Children.Add(close);
        dialog.ShowDialog();
    }

    private async Task ShowSharedLinksDialogAsync(ChatEntry chat)
    {
        await EnsureChatHistoryLoadedAsync(chat);

        var dialog = CreateChatDialog("Links", chat.Name, out var panel);
        dialog.Width = 480;
        dialog.Height = 440;

        var links = new List<(string Url, string Sender, DateTime SentAt)>();
        foreach (var message in chat.Messages.OrderByDescending(m => m.SentAt))
        {
            if (string.IsNullOrWhiteSpace(message.Text))
                continue;

            foreach (Match match in UrlRegex.Matches(message.Text))
            {
                string raw = match.Value.TrimEnd('.', ',', ';', ')', ']');
                links.Add((raw, message.Sender, message.SentAt));
            }
        }

        if (links.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "No shared links yet.",
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                FontSize = 15,
                Margin = new Thickness(0, 50, 0, 50)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
            panel.Children.Add(empty);
        }
        else
        {
            var list = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                MaxHeight = 250
            };

            foreach (var link in links)
            {
                var row = new Border
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    CornerRadius = new CornerRadius(8)
                };
                row.SetResourceReference(Border.BackgroundProperty, "Brush381019");

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var icon = new Wpf.Ui.Controls.SymbolIcon
                {
                    Symbol = Wpf.Ui.Controls.SymbolRegular.Link24,
                    FontSize = 20,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                };
                icon.SetResourceReference(Control.ForegroundProperty, "BrushF04B70");
                Grid.SetColumn(icon, 0);

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var urlBlock = new TextBlock
                {
                    Text = link.Url,
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = link.Url
                };
                urlBlock.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

                var metaBlock = new TextBlock
                {
                    Text = $"{link.Sender} • {link.SentAt:dd.MM HH:mm}",
                    FontSize = 11,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                metaBlock.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

                infoStack.Children.Add(urlBlock);
                infoStack.Children.Add(metaBlock);
                Grid.SetColumn(infoStack, 1);

                var openBtn = CreateDialogButton("Open", true);
                openBtn.MinWidth = 66;
                openBtn.Height = 30;
                openBtn.FontSize = 12;
                openBtn.Margin = new Thickness(8, 0, 0, 0);
                openBtn.Click += (_, _) =>
                {
                    try
                    {
                        string target = link.Url.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                            ? $"https://{link.Url}"
                            : link.Url;

                        Process.Start(new ProcessStartInfo
                        {
                            FileName = target,
                            UseShellExecute = true
                        });
                    }
                    catch (Exception ex)
                    {
                        ShowError(ex.Message);
                    }
                };
                Grid.SetColumn(openBtn, 2);

                grid.Children.Add(icon);
                grid.Children.Add(infoStack);
                grid.Children.Add(openBtn);
                row.Child = grid;
                list.Items.Add(row);
            }

            panel.Children.Add(list);
        }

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
        if (chat.ChatId is not int chatId)
            return;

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

    private async Task ShowGroupMembersDialogAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        var dialog = CreateChatDialog(
            "Members", chat.Name, out var panel);
        dialog.Height = 420;

        var statusText = new TextBlock
        {
            Text = "Loading members...",
            TextAlignment = TextAlignment.Center,
            FontSize = 14,
            Margin = new Thickness(0, 20, 0, 20)
        };
        statusText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
        panel.Children.Add(statusText);

        var membersList = new ListBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            MaxHeight = 200,
            Visibility = Visibility.Collapsed
        };
        panel.Children.Add(membersList);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var addBtn = CreateDialogButton("Add member", true);
        addBtn.Click += (_, _) =>
        {
            dialog.Close();
            ShowAddMemberDialog(chat);
        };

        var closeBtn = CreateDialogButton("Close", false);
        closeBtn.IsCancel = true;

        buttons.Children.Add(addBtn);
        buttons.Children.Add(closeBtn);
        panel.Children.Add(buttons);

        dialog.Loaded += async (_, _) =>
        {
            var res = await UchatClientService.Instance.GetGroupMembersAsync(chatId);
            if (!res.Success || res.Members is null)
            {
                statusText.Text = res.Error ?? "Failed to load members.";
                return;
            }

            statusText.Visibility = Visibility.Collapsed;
            membersList.Visibility = Visibility.Visible;

            foreach (var m in res.Members)
            {
                var row = new Border
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    CornerRadius = new CornerRadius(8)
                };
                row.SetResourceReference(Border.BackgroundProperty, "Brush381019");

                var rowGrid = new Grid();
                var nameBlock = new TextBlock
                {
                    Text = m.Username,
                    FontSize = 14,
                    FontWeight = FontWeights.Medium,
                    VerticalAlignment = VerticalAlignment.Center
                };
                nameBlock.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

                var dateBlock = new TextBlock
                {
                    Text = m.JoinedAtUtc.ToLocalTime().ToString("dd.MM HH:mm"),
                    FontSize = 12,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                dateBlock.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

                rowGrid.Children.Add(nameBlock);
                rowGrid.Children.Add(dateBlock);
                row.Child = rowGrid;

                membersList.Items.Add(row);
            }
        };

        dialog.ShowDialog();
    }

    private void ShowAddMemberDialog(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        var dialog = CreateChatDialog(
            "Add member",
            $"Enter username to add to {chat.Name}.",
            out var panel);

        var input = new TextBox
        {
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

        var add = CreateDialogButton("Add", true);
        add.IsDefault = true;
        add.Click += async (_, _) =>
        {
            string username = input.Text.Trim();
            if (string.IsNullOrEmpty(username))
            {
                errorText.Text = "Enter a username.";
                errorText.Visibility = Visibility.Visible;
                return;
            }

            add.IsEnabled = false;
            try
            {
                var res = await UchatClientService.Instance.AddGroupMemberAsync(chatId, username);
                if (!res.Success)
                {
                    errorText.Text = res.Error ?? "Failed to add member.";
                    errorText.Visibility = Visibility.Visible;
                    return;
                }

                dialog.Close();
                _ = ShowGroupMembersDialogAsync(chat);
            }
            finally
            {
                add.IsEnabled = true;
            }
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(add);
        panel.Children.Add(buttons);

        dialog.Loaded += (_, _) => input.Focus();
        dialog.ShowDialog();
    }

    private void ShowChatFeatureDialog(string feature, ChatEntry chat)
    {
        var dialog = CreateChatDialog(
            feature == "Leave group" ? "Leave group?" : feature,
            feature == "Leave group"
                ? $"Are you sure you want to leave {chat.Name}?"
                : chat.Name,
            out var panel);

        void AddInput(string placeholder)
        {
            var label = new TextBlock
            {
                Text = placeholder,
                FontSize = 14,
                Margin = new Thickness(0, 0, 0, 6)
            };

            label.SetResourceReference(
                TextBlock.ForegroundProperty, "BrushFFF5F6");

            var input = new TextBox
            {
                Height = 36,
                FontSize = 14,
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 0, 14)
            };

            ApplyChatTheme(input);
            panel.Children.Add(label);
            panel.Children.Add(input);
        }

        string action = "";

        switch (feature)
        {
            case "Add members":
                AddInput("Search by username");
                action = "Add";
                break;

            case "Pinned messages":
                var empty = new TextBlock
                {
                    Text = "Pinned messages will appear here.",
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 40, 0, 20),
                    FontSize = 15
                };

                empty.SetResourceReference(
                    TextBlock.ForegroundProperty, "BrushC6A4AD");

                panel.Children.Add(empty);
                break;

            case "Create task":
                dialog.Height = 460;
                AddInput("Task title");
                AddInput("Description");
                AddInput("Due date");
                action = "Create task";
                break;

            case "Leave group":
                var warning = new TextBlock
                {
                    Text = "You may lose access to this conversation.",
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 14
                };

                warning.SetResourceReference(
                    TextBlock.ForegroundProperty, "BrushF04B70");

                panel.Children.Add(warning);
                action = "Leave";
                break;
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancel = CreateDialogButton(
            action == "" ? "Close" : "Cancel",
            action == "");

        cancel.IsCancel = true;
        buttons.Children.Add(cancel);

        if (action != "")
        {
            var confirm = CreateDialogButton(action, true);
            confirm.IsEnabled = false;
            confirm.ToolTip = "Server integration required";
            buttons.Children.Add(confirm);
        }

        panel.Children.Add(buttons);
        dialog.ShowDialog();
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

        var delete = CreateDialogButton("Delete", true);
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

            chat.Messages.Remove(message);
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(delete);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
    }
}
