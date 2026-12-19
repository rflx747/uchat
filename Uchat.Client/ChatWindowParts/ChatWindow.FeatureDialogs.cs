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
    private void ShowChatFeatureDialog(string feature, ChatEntry chat)
    {
        if (feature == "Create task")
        {
            ShowCreateTaskDialog(chat);
            return;
        }

        if (feature == "Leave group")
        {
            ShowLeaveGroupDialog(chat);
            return;
        }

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

    private void ShowCreateTaskDialog(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        var isGroup = chat.Type != "Private";
        var isStudyGroup = chat.Type == "Study group";
        var isAdmin = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase);

        var dialog = CreateChatDialog("Create task", chat.Name, out var panel);
        dialog.Width = 440;
        dialog.MinHeight = 0;
        dialog.Height = double.NaN;
        dialog.SizeToContent = SizeToContent.Height;

        if (dialog.Content is FrameworkElement root)
        {
            root.Width = double.NaN;
            root.Height = double.NaN;
            root.MinWidth = 0;
            root.MinHeight = 0;
        }

        TextBox AddField(string title, string initialText = "", bool multiline = false)
        {
            var label = new TextBlock
            {
                Text = title,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4)
            };
            label.Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6");

            var input = new TextBox
            {
                Text = initialText,
                Height = multiline ? 64 : 36,
                FontSize = 14,
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 8),
                AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center
            };
            ApplyChatTheme(input);

            panel.Children.Add(label);
            panel.Children.Add(input);
            return input;
        }

        var titleInput = AddField("Task title");
        var subjectInput = AddField("Subject", isGroup ? chat.Name : "");
        var descInput = AddField("Description", "", multiline: true);

        var dateLabel = new TextBlock
        {
            Text = "Due date",
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 4)
        };

        dateLabel.Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6");
        var dueDatePicker = new DatePicker
        {
            SelectedDate = DateTime.Today.AddDays(1),
            Height = 36,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 8),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        ApplyChatTheme(dueDatePicker);

        panel.Children.Add(dateLabel);
        panel.Children.Add(dueDatePicker);

        string? selectedMaterialPath = null;

        var fileLabel = new TextBlock
        {
            Text = "Attachment (optional)",
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 4)
        };
        fileLabel.Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6");
        panel.Children.Add(fileLabel);

        var fileRow = new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 10)
        };

        var fileButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };

        var attachFileBtn = CreateDialogButton("Attach file", false);
        var removeFileBtn = CreateDialogButton("Remove", false);
        removeFileBtn.Margin = new Thickness(8, 0, 0, 0);
        removeFileBtn.Visibility = Visibility.Collapsed;

        fileButtons.Children.Add(attachFileBtn);
        fileButtons.Children.Add(removeFileBtn);
        DockPanel.SetDock(fileButtons, Dock.Right);

        var fileNameText = new TextBlock
        {
            Text = "No file attached",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0)
        };
        fileNameText.Foreground = DialogBrush("BrushD4A3AE", "#D4A3AE");

        fileRow.Children.Add(fileButtons);
        fileRow.Children.Add(fileNameText);
        panel.Children.Add(fileRow);

        removeFileBtn.Click += (_, _) =>
        {
            selectedMaterialPath = null;
            fileNameText.Text = "No file attached";
            fileNameText.Foreground = DialogBrush("BrushD4A3AE", "#D4A3AE");
            attachFileBtn.Content = "Attach file";
            removeFileBtn.Visibility = Visibility.Collapsed;
        };

        CheckBox? assignAllCheck = null;

        if (isStudyGroup && isAdmin)
        {
            var info = new TextBlock
            {
                Text = "Will be assigned to all students in this study group.",
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            info.Foreground = DialogBrush("BrushF04B70", "#F04B70");
            panel.Children.Add(info);
        }
        else if (isGroup && !isStudyGroup && isAdmin)
        {
            assignAllCheck = new CheckBox
            {
                Content = "Assign to all group members",
                IsChecked = false,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 12)
            };
            assignAllCheck.Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6");
            panel.Children.Add(assignAllCheck);
        }
        else
        {
            var info = new TextBlock
            {
                Text = "Task will be created for you only.",
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            info.Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6");
            panel.Children.Add(info);
        }

        var errorText = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 10)
        };
        errorText.Foreground = DialogBrush("BrushF04B70", "#F04B70");
        panel.Children.Add(errorText);

        attachFileBtn.Click += (_, _) =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "All files (*.*)|*.*"
            };

            if (picker.ShowDialog() != true)
                return;

            var info = new System.IO.FileInfo(picker.FileName);
            if (info.Length == 0)
            {
                errorText.Text = "Selected file is empty.";
                errorText.Visibility = Visibility.Visible;
                return;
            }
            if (info.Length > 10 * 1024 * 1024)
            {
                errorText.Text = "File size cannot exceed 10 MB.";
                errorText.Visibility = Visibility.Visible;
                return;
            }

            errorText.Visibility = Visibility.Collapsed;
            selectedMaterialPath = picker.FileName;
            fileNameText.Text = System.IO.Path.GetFileName(selectedMaterialPath);
            fileNameText.Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6");
            attachFileBtn.Content = "Replace";
            removeFileBtn.Visibility = Visibility.Visible;
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var create = CreateDialogButton("Create task", true);
        create.Click += async (_, _) =>
        {
            var title = titleInput.Text.Trim();
            if (string.IsNullOrWhiteSpace(title))
            {
                errorText.Text = "Task title is required.";
                errorText.Visibility = Visibility.Visible;
                return;
            }

            if (dueDatePicker.SelectedDate is not DateTime selectedDate)
            {
                errorText.Text = "Please select a due date.";
                errorText.Visibility = Visibility.Visible;
                return;
            }

            errorText.Visibility = Visibility.Collapsed;
            create.IsEnabled = false;

            try
            {
                string? materialName = null;
                string? materialBase64 = null;

                if (!string.IsNullOrWhiteSpace(selectedMaterialPath))
                {
                    var bytes = await System.IO.File.ReadAllBytesAsync(selectedMaterialPath);
                    materialName = System.IO.Path.GetFileName(selectedMaterialPath);
                    materialBase64 = Convert.ToBase64String(bytes);
                }
                var assignToGroup = assignAllCheck?.IsChecked == true;
                var res = await UchatClientService.Instance.CreateTaskAsync(
                    title,
                    subjectInput.Text.Trim(),
                    descInput.Text.Trim(),
                    selectedDate,
                    chatId,
                    assignToGroup,
                    materialName,
                    materialBase64);

                if (!res.Success)
                {
                    errorText.Text = res.Error ?? "Failed to create task.";
                    errorText.Visibility = Visibility.Visible;
                    return;
                }

                dialog.Close();

                var toastText = assignToGroup
                    ? $"Task \"{title}\" assigned to {chat.Name}"
                    : $"Task \"{title}\" created for {chat.Name}";
                ShowCompactToast(toastText);
            }
            finally
            {
                create.IsEnabled = true;
            }
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(create);
        panel.Children.Add(buttons);

        dialog.Loaded += (_, _) => titleInput.Focus();
        dialog.ShowDialog();
    }

    private async Task ShowForwardMessageDialogAsync(ChatMessageItem message)
    {
        if (selectedChat?.ChatId is not int sourceChatId)
            return;

        var targets = chats
            .Where(c => c.ChatId.HasValue
                && (c.Type != "Channel"
                    || string.Equals(c.Role, "Admin", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (targets.Count == 0)
        {
            ShowCompactToast("No chats available to forward to.");
            return;
        }

        string preview = BuildClientMessagePreview(message.Text, message.AttachmentName, message.IsMedia);
        var dialog = CreateChatDialog("Forward message", "Select a chat", out var panel);
        dialog.Width = 440;
        dialog.Height = 520;

        var previewCard = new Border
        {
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 0, 10),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1)
        };
        previewCard.SetResourceReference(Border.BackgroundProperty, "Brush26060D");
        previewCard.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

        var previewStack = new DockPanel();
        var previewLabel = new TextBlock
        {
            Text = "Forwarding: ",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        previewLabel.SetResourceReference(TextBlock.ForegroundProperty, "BrushF04B70");
        DockPanel.SetDock(previewLabel, Dock.Left);

        var previewText = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(preview) ? "Message" : preview,
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        previewText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

        previewStack.Children.Add(previewLabel);
        previewStack.Children.Add(previewText);
        previewCard.Child = previewStack;
        panel.Children.Add(previewCard);

        var searchBox = new TextBox
        {
            Height = 36,
            FontSize = 13,
            Padding = new Thickness(10, 6, 10, 6),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        ApplyChatTheme(searchBox);

        var searchHost = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        var searchPlaceholder = new TextBlock
        {
            Text = "Search chats...",
            FontSize = 13,
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        searchPlaceholder.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
        searchHost.Children.Add(searchBox);
        searchHost.Children.Add(searchPlaceholder);
        panel.Children.Add(searchHost);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 290,
            Margin = new Thickness(0, 0, -4, 0)
        };
        var itemsPanel = new StackPanel
        {
            Margin = new Thickness(0, 0, 12, 0)
        };
        scroll.Content = itemsPanel;
        panel.Children.Add(scroll);

        var emptySearchText = new TextBlock
        {
            Text = "No matching chats.",
            FontSize = 13,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 24, 0, 24),
            Visibility = Visibility.Collapsed
        };
        emptySearchText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
        panel.Children.Add(emptySearchText);

        ChatEntry? chosenChat = null;
        var rows = new List<(ChatEntry Chat, Border Card, string SearchKey)>();

        foreach (var target in targets)
        {
            var card = new Border
            {
                Padding = new Thickness(10, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 6),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            card.SetResourceReference(Border.BackgroundProperty, "Brush381019");
            card.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var avatar = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            avatar.SetResourceReference(Border.BackgroundProperty, "Brush900D30");

            AttachChatAvatar(avatar, target);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nameText = new TextBlock
            {
                Text = target.Name,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            nameText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

            var typeText = new TextBlock
            {
                Text = target.Type,
                FontSize = 11,
                Margin = new Thickness(0, 1, 0, 0)
            };
            typeText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

            textStack.Children.Add(nameText);
            textStack.Children.Add(typeText);

            var arrowTb = new TextBlock
            {
                Text = "›",
                FontSize = 18,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            arrowTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

            Grid.SetColumn(avatar, 0);
            Grid.SetColumn(textStack, 1);
            Grid.SetColumn(arrowTb, 2);
            grid.Children.Add(avatar);
            grid.Children.Add(textStack);
            grid.Children.Add(arrowTb);
            card.Child = grid;

            card.MouseEnter += (_, _) => card.SetResourceReference(Border.BorderBrushProperty, "BrushF04B70");
            card.MouseLeave += (_, _) => card.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");
            card.MouseLeftButtonUp += (_, _) =>
            {
                chosenChat = target;
                dialog.DialogResult = true;
                dialog.Close();
            };

            itemsPanel.Children.Add(card);
            rows.Add((target, card, $"{target.Name} {target.Type}".ToLowerInvariant()));
        }

        searchBox.TextChanged += (_, _) =>
        {
            string q = searchBox.Text.Trim().ToLowerInvariant();
            searchPlaceholder.Visibility = string.IsNullOrEmpty(searchBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;

            int visibleCount = 0;
            foreach (var row in rows)
            {
                bool match = string.IsNullOrEmpty(q) || row.SearchKey.Contains(q);
                row.Card.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (match)
                    visibleCount++;
            }

            emptySearchText.Visibility = visibleCount == 0 ? Visibility.Visible : Visibility.Collapsed;
        };

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var cancelBtn = CreateDialogButton("Cancel", false);
        cancelBtn.IsCancel = true;
        cancelBtn.Click += (_, _) => dialog.Close();
        footer.Children.Add(cancelBtn);
        panel.Children.Add(footer);

        dialog.Loaded += (_, _) => searchBox.Focus();

        if (dialog.ShowDialog() != true || chosenChat?.ChatId is not int targetChatId)
            return;

        var res = await UchatClientService.Instance.ForwardMessageAsync(sourceChatId, message.MessageId, targetChatId);
        if (!res.Success)
        {
            ShowError(res.Error ?? "Failed to forward message.");
            return;
        }

        ShowCompactToast($"Forwarded to {chosenChat.Name}");
    }

    private static void SetAvatarImage(Border avatar, ImageSource img)
    {
        var ellipse = new EllipseGeometry(
            new Point(17, 17),
            17,
            17);

        avatar.Child = new Image
        {
            Source = img,
            Width = 34,
            Height = 34,
            Stretch = Stretch.UniformToFill,
            Clip = ellipse
        };
    }

    private static void AttachChatAvatar(Border avatar, ChatEntry target)
    {
        if (target.AvatarImage is ImageSource cachedImg)
        {
            SetAvatarImage(avatar, cachedImg);
            return;
        }

        string initial = string.IsNullOrWhiteSpace(target.Name)
            ? "?"
            : target.Name.Trim()[0].ToString().ToUpperInvariant();

        avatar.Child = new TextBlock
        {
            Text = initial,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (target.Type == "Private" && target.OtherUserId is int userId && userId > 0)
            _ = LoadPeerAvatarAsync(avatar, target, userId);
    }

    private static async Task LoadPeerAvatarAsync(Border avatar, ChatEntry target, int userId)
    {
        var img = await AvatarService.Instance.GetAvatarAsync(userId);
        if (img is null)
            return;

        target.AvatarImage = img;

        await avatar.Dispatcher.InvokeAsync(() =>
        {
            SetAvatarImage(avatar, img);
        });
    }

    private async Task ShowPinnedMessagesDialogAsync(ChatEntry? targetChat = null)
    {
        var chat = targetChat ?? selectedChat;
        if (chat?.ChatId is not int chatId)
            return;

        if (chat.PinnedMessages.Count == 0)
        {
            var emptyDialog = CreateChatDialog(
                "Pinned messages",
                "No pinned messages in this chat yet.",
                out var emptyPanel);
            emptyDialog.Width = 400;
            emptyDialog.Height = 200;

            var hint = new TextBlock
            {
                Text = "Right-click any message in this chat and choose \"Pin\" to save it here.",
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
            emptyPanel.Children.Add(hint);

            var okBtn = CreateDialogButton("Close", false);
            okBtn.HorizontalAlignment = HorizontalAlignment.Right;
            okBtn.Margin = new Thickness(0, 16, 0, 0);
            okBtn.Click += (_, _) => emptyDialog.Close();
            emptyPanel.Children.Add(okBtn);

            emptyDialog.ShowDialog();
            return;
        }

        var dialog = CreateChatDialog(
            $"Pinned messages ({chat.PinnedMessages.Count})",
            "Click a message to jump to it",
            out var panel);
        dialog.Width = 440;
        dialog.Height = 450;

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 280
        };
        var itemsStack = new StackPanel();
        scroll.Content = itemsStack;

        int? jumpToMessageId = null;

        foreach (var pin in chat.PinnedMessages.ToList())
        {
            var card = new Border
            {
                Padding = new Thickness(12, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 8),
                CornerRadius = new CornerRadius(8)
            };
            card.SetResourceReference(Border.BackgroundProperty, "Brush381019");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel { Cursor = System.Windows.Input.Cursors.Hand };
            var senderTb = new TextBlock
            {
                Text = pin.Sender,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            senderTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushF04B70");

            var previewTb = new TextBlock
            {
                Text = pin.Preview,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            previewTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

            textStack.Children.Add(senderTb);
            textStack.Children.Add(previewTb);
            textStack.MouseLeftButtonUp += (_, _) =>
            {
                jumpToMessageId = pin.MessageId;
                dialog.DialogResult = true;
                dialog.Close();
            };

            var unpinBtn = CreateDialogButton("Unpin", false);
            unpinBtn.Padding = new Thickness(10, 4, 10, 4);
            unpinBtn.Margin = new Thickness(10, 0, 0, 0);
            unpinBtn.VerticalAlignment = VerticalAlignment.Center;
            unpinBtn.Click += async (_, _) =>
            {
                var res = await UchatClientService.Instance.PinMessageAsync(chatId, pin.MessageId, false);
                if (!res.Success)
                {
                    ShowError(res.Error ?? "Failed to unpin message.");
                    return;
                }

                itemsStack.Children.Remove(card);
                if (itemsStack.Children.Count == 0)
                    dialog.Close();
            };

            Grid.SetColumn(textStack, 0);
            Grid.SetColumn(unpinBtn, 1);
            grid.Children.Add(textStack);
            grid.Children.Add(unpinBtn);
            card.Child = grid;
            itemsStack.Children.Add(card);
        }

        panel.Children.Add(scroll);

        var closeBtn = CreateDialogButton("Close", false);
        closeBtn.HorizontalAlignment = HorizontalAlignment.Right;
        closeBtn.Margin = new Thickness(0, 12, 0, 0);
        closeBtn.Click += (_, _) => dialog.Close();
        panel.Children.Add(closeBtn);

        if (dialog.ShowDialog() == true && jumpToMessageId is int targetId && ReferenceEquals(chat, selectedChat))
            await ScrollToMessageAsync(targetId);
    }
}
