using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf;

public partial class ChatWindow
{
    private event Action<CommentAddedDto>? ActiveCommentReceived;

    private void OnCommentAdded(CommentAddedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var chat = chats.FirstOrDefault(c => c.ChatId == dto.ChatId);
            var message = chat?.Messages.FirstOrDefault(m => m.MessageId == dto.MessageId);
            if (message != null)
                message.CommentCount = dto.CommentCount;

            ActiveCommentReceived?.Invoke(dto);
        });

    private void OpenComments_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement el ||
            el.DataContext is not ChatMessageItem message ||
            selectedChat?.ChatId is not int chatId)
        {
            return;
        }

        if (selectedChat.IsPreview)
        {
            NotificationWindow.Show(this, "Subscribe to the channel to view and post comments.", "Channel preview");
            return;
        }

        if (selectedChat.Type != "Channel" || !selectedChat.CommentsEnabled)
            return;

        ShowCommentsDialog(selectedChat, chatId, message);
    }

    private void DiscoverChannels_Click(object sender, RoutedEventArgs e)
    {
        ShowDiscoverChannelsDialog();
    }

    private async void SubscribePreviewChannel_Click(object sender, RoutedEventArgs e)
    {
        if (selectedChat == null || !selectedChat.IsPreview || selectedChat.ChatId is not int chatId)
            return;

        if (sender is Button btn)
            btn.IsEnabled = false;

        try
        {
            var subRes = await UchatClientService.Instance.SubscribeChannelAsync(chatId);
            if (!subRes.Success || subRes.Chat is null)
            {
                NotificationWindow.Show(this, subRes.Error ?? "Failed to subscribe.", "Error");
                return;
            }

            var c = subRes.Chat;
            var existing = chats.FirstOrDefault(x => x.ChatId == c.Id);
            if (existing == null)
            {
                selectedChat.IsPreview = false;
                selectedChat.Role = c.Role;
                selectedChat.CommentsEnabled = c.CommentsEnabled;
                selectedChat.IsPublic = c.IsPublic;
                selectedChat.LastMessageAtLocal = c.LastMessageAtUtc?.ToLocalTime();
                chats.Insert(0, selectedChat);
                existing = selectedChat;
            }
            else
            {
                existing.IsPreview = false;
                existing.Role = c.Role;
                existing.CommentsEnabled = c.CommentsEnabled;
                existing.IsPublic = c.IsPublic;
            }

            if (currentChatFilter != "All" && currentChatFilter != "Channels")
                currentChatFilter = "Channels";
            ChatSearch.Text = string.Empty;
            RefreshChats();
            ChatList.SelectedItem = existing;
            UpdateChannelInputState();
        }
        finally
        {
            if (sender is Button btn2)
                btn2.IsEnabled = true;
        }
    }

    private Button CreateCloseDialogButton()
    {
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 2,2 L 12,12 M 12,2 L 2,12"),
            Stroke = Brushes.White,
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 12,
            Height = 12,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.Name = "CloseBg";
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        borderFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);

        var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        contentFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        contentFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        borderFactory.AppendChild(contentFactory);

        var template = new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, DialogBrush("Brush591426", "#591426"), "CloseBg"));
        template.Triggers.Add(hoverTrigger);

        return new Button
        {
            Content = icon,
            Width = 32,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            IsCancel = true,
            Template = template
        };
    }

    private Button CreateRoundedActionButton(
        string text,
        bool isPrimary,
        double height = 34,
        double? width = null,
        Thickness? padding = null)
    {
        var bgBrush = isPrimary
            ? DialogBrush("Brush900D30", "#900D30")
            : DialogBrush("Brush591426", "#591426");
        var hoverBrush = isPrimary
            ? DialogBrush("BrushB51640", "#B51640")
            : DialogBrush("Brush65303D", "#65303D");

        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.Name = "BtnBg";
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        borderFactory.SetValue(Border.BackgroundProperty, bgBrush);
        borderFactory.SetValue(Border.PaddingProperty, padding ?? new Thickness(14, 0, 14, 0));

        var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        contentFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        contentFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        borderFactory.AppendChild(contentFactory);

        var template = new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBrush, "BtnBg"));
        template.Triggers.Add(hoverTrigger);

        var btn = new Button
        {
            Content = text,
            Height = height,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Template = template
        };

        if (width.HasValue)
            btn.Width = width.Value;

        return btn;
    }

    private async Task OpenChannelPreviewAsync(PublicChannelDto channel)
    {
        var existing = chats.FirstOrDefault(x => x.ChatId == channel.ChatId);
        if (existing != null)
        {
            if (currentChatFilter != "All" && currentChatFilter != "Channels")
                currentChatFilter = "Channels";
            ChatSearch.Text = string.Empty;
            RefreshChats();
            ChatList.SelectedItem = existing;
            return;
        }

        isRefreshingChats = true;
        ChatList.SelectedItem = null;
        isRefreshingChats = false;

        var previewEntry = new ChatEntry
        {
            Id = channel.ChatId,
            ChatId = channel.ChatId,
            Name = channel.Title,
            Type = "Channel",
            Role = "Member",
            CommentsEnabled = channel.CommentsEnabled,
            IsPublic = true,
            IsPreview = true
        };

        await OpenChatAsync(previewEntry);
    }

    private void ShowCommentsDialog(ChatEntry chat, int chatId, ChatMessageItem message)
    {
        var dialog = new Window
        {
            Owner = this,
            Title = "Comments",
            Width = 480,
            Height = 600,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Background = Brushes.Transparent,
            FontFamily = new FontFamily("Segoe UI")
        };

        var rootBorder = new Border
        {
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24)
        };
        rootBorder.SetResourceReference(Border.BackgroundProperty, "Brush26060D");
        rootBorder.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        headerGrid.MouseLeftButtonDown += (_, args) =>
        {
            if (args.LeftButton == MouseButtonState.Pressed)
                dialog.DragMove();
        };

        var titleStack = new StackPanel();
        var titleText = new TextBlock
        {
            Text = "Comments",
            FontSize = 24,
            FontWeight = FontWeights.Light
        };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

        var subtitleText = new TextBlock
        {
            Text = chat.Name,
            FontSize = 13,
            Margin = new Thickness(0, 2, 0, 0)
        };
        subtitleText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

        titleStack.Children.Add(titleText);
        titleStack.Children.Add(subtitleText);
        headerGrid.Children.Add(titleStack);
        headerGrid.Children.Add(CreateCloseDialogButton());
        Grid.SetRow(headerGrid, 0);
        layout.Children.Add(headerGrid);

        var postPreview = !string.IsNullOrWhiteSpace(message.Text)
            ? message.Text
            : (!string.IsNullOrWhiteSpace(message.AttachmentName) ? $"Attachment: {message.AttachmentName}" : "Post");

        var postBox = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 0, 12)
        };
        postBox.SetResourceReference(Border.BackgroundProperty, "Brush381019");
        postBox.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

        var postText = new Emoji.Wpf.TextBlock
        {
            Text = $"{message.Sender}: {postPreview}",
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 64
        };
        postText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");
        postBox.Child = postText;
        Grid.SetRow(postBox, 1);
        layout.Children.Add(postBox);

        var commentsPanel = new StackPanel();
        var scrollViewer = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = commentsPanel,
            Margin = new Thickness(0, 0, 0, 10)
        };
        Grid.SetRow(scrollViewer, 2);
        layout.Children.Add(scrollViewer);

        var statusLabel = new TextBlock
        {
            Text = "Loading comments...",
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 24, 0, 0)
        };
        statusLabel.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
        commentsPanel.Children.Add(statusLabel);

        var errorText = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8)
        };
        errorText.SetResourceReference(TextBlock.ForegroundProperty, "BrushF04B70");
        Grid.SetRow(errorText, 3);
        layout.Children.Add(errorText);

        var inputGrid = new Grid();
        inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var commentInput = new TextBox
        {
            Height = 40,
            FontSize = 14,
            Padding = new Thickness(12, 8, 12, 8),
            VerticalContentAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 8, 0)
        };
        commentInput.SetResourceReference(Control.BackgroundProperty, "Brush381019");
        commentInput.SetResourceReference(Control.ForegroundProperty, "BrushFFF5F6");
        commentInput.SetResourceReference(Control.BorderBrushProperty, "Brush65303D");
        commentInput.SetResourceReference(TextBox.CaretBrushProperty, "BrushFFF5F6");
        Grid.SetColumn(commentInput, 0);
        inputGrid.Children.Add(commentInput);

        var sendBtn = CreateRoundedActionButton("Send", isPrimary: true, height: 40, width: 84);
        Grid.SetColumn(sendBtn, 1);
        inputGrid.Children.Add(sendBtn);

        Grid.SetRow(inputGrid, 4);
        layout.Children.Add(inputGrid);

        rootBorder.Child = layout;
        dialog.Content = rootBorder;

        var renderedIds = new HashSet<int>();
        var currentUser = UchatClientService.Instance.CurrentUsername;

        void AppendCommentCard(MessageCommentDto c)
        {
            if (!renderedIds.Add(c.Id))
                return;

            if (commentsPanel.Children.Contains(statusLabel))
                commentsPanel.Children.Remove(statusLabel);

            bool isMine = string.Equals(c.Sender, currentUser, StringComparison.OrdinalIgnoreCase);

            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };
            card.SetResourceReference(Border.BackgroundProperty, isMine ? "Brush591426" : "Brush381019");
            card.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

            var cardStack = new StackPanel();
            var metaGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };

            var authorTb = new TextBlock
            {
                Text = c.Sender,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            authorTb.SetResourceReference(TextBlock.ForegroundProperty, isMine ? "BrushFFF5F6" : "BrushF04B70");
            metaGrid.Children.Add(authorTb);

            var timeTb = new TextBlock
            {
                Text = c.SentAtUtc.ToLocalTime().ToString("dd.MM HH:mm"),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            timeTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
            metaGrid.Children.Add(timeTb);

            var bodyTb = new Emoji.Wpf.TextBlock
            {
                Text = c.Text,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap
            };
            bodyTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

            cardStack.Children.Add(metaGrid);
            cardStack.Children.Add(bodyTb);
            card.Child = cardStack;

            commentsPanel.Children.Add(card);
            scrollViewer.ScrollToEnd();
        }

        void HandleIncomingComment(CommentAddedDto dto)
        {
            if (dto.ChatId != chatId || dto.MessageId != message.MessageId)
                return;

            AppendCommentCard(dto.Comment);
        }

        ActiveCommentReceived += HandleIncomingComment;
        dialog.Closed += (_, _) => ActiveCommentReceived -= HandleIncomingComment;

        async Task SendCommentAsync()
        {
            var text = commentInput.Text.Trim();
            if (string.IsNullOrEmpty(text))
                return;

            sendBtn.IsEnabled = false;
            errorText.Visibility = Visibility.Collapsed;

            var res = await UchatClientService.Instance.AddCommentAsync(chatId, message.MessageId, text);
            sendBtn.IsEnabled = true;

            if (!res.Success)
            {
                errorText.Text = res.Error ?? "Failed to post comment.";
                errorText.Visibility = Visibility.Visible;
                return;
            }

            commentInput.Text = string.Empty;
            if (res.Comment != null)
                AppendCommentCard(res.Comment);

            message.CommentCount = res.CommentCount;
            commentInput.Focus();
        }

        sendBtn.Click += async (_, _) => await SendCommentAsync();
        commentInput.KeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                args.Handled = true;
                await SendCommentAsync();
            }
        };

        dialog.Loaded += async (_, _) =>
        {
            commentInput.Focus();
            var res = await UchatClientService.Instance.GetCommentsAsync(chatId, message.MessageId);
            if (!res.Success)
            {
                statusLabel.Text = res.Error ?? "Failed to load comments.";
                return;
            }

            if (res.Comments is null || res.Comments.Count == 0)
            {
                statusLabel.Text = "No comments yet. Be the first to comment!";
                return;
            }

            foreach (var c in res.Comments)
                AppendCommentCard(c);

            message.CommentCount = res.Comments.Count;
        };

        dialog.ShowDialog();
    }

    private void ShowDiscoverChannelsDialog()
    {
        var dialog = new Window
        {
            Owner = this,
            Title = "Discover channels",
            Width = 540,
            Height = 580,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Background = Brushes.Transparent,
            FontFamily = new FontFamily("Segoe UI")
        };

        var rootBorder = new Border
        {
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24)
        };
        rootBorder.SetResourceReference(Border.BackgroundProperty, "Brush26060D");
        rootBorder.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        headerGrid.MouseLeftButtonDown += (_, args) =>
        {
            if (args.LeftButton == MouseButtonState.Pressed)
                dialog.DragMove();
        };

        var titleStack = new StackPanel();
        var titleText = new TextBlock
        {
            Text = "Discover channels",
            FontSize = 24,
            FontWeight = FontWeights.Light
        };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

        var subtitleText = new TextBlock
        {
            Text = "Find public channels, preview posts, or subscribe",
            FontSize = 13,
            Margin = new Thickness(0, 2, 0, 0)
        };
        subtitleText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

        titleStack.Children.Add(titleText);
        titleStack.Children.Add(subtitleText);
        headerGrid.Children.Add(titleStack);
        headerGrid.Children.Add(CreateCloseDialogButton());

        Grid.SetRow(headerGrid, 0);
        layout.Children.Add(headerGrid);

        var searchInput = new Wpf.Ui.Controls.TextBox
        {
            Height = 40,
            PlaceholderText = "Search public channels...",
            Icon = new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.Search24 },
            Margin = new Thickness(0, 0, 0, 14)
        };
        searchInput.SetResourceReference(Control.BackgroundProperty, "Brush381019");
        searchInput.SetResourceReference(Control.ForegroundProperty, "BrushFFF5F6");
        searchInput.SetResourceReference(Control.BorderBrushProperty, "Brush65303D");

        Grid.SetRow(searchInput, 1);
        layout.Children.Add(searchInput);

        var listPanel = new StackPanel();
        var scrollViewer = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = listPanel
        };
        Grid.SetRow(scrollViewer, 2);
        layout.Children.Add(scrollViewer);

        var errorText = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 10, 0, 0)
        };
        errorText.SetResourceReference(TextBlock.ForegroundProperty, "BrushF04B70");
        Grid.SetRow(errorText, 3);
        layout.Children.Add(errorText);

        rootBorder.Child = layout;
        dialog.Content = rootBorder;

        int searchVersion = 0;

        async Task LoadChannelsAsync(string? query)
        {
            int currentVersion = ++searchVersion;
            errorText.Visibility = Visibility.Collapsed;

            if (listPanel.Children.Count == 0)
            {
                var loading = new TextBlock
                {
                    Text = "Searching channels...",
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 24, 0, 0)
                };
                loading.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
                listPanel.Children.Add(loading);
            }

            var res = await UchatClientService.Instance.SearchChannelsAsync(query);
            if (currentVersion != searchVersion)
                return;

            listPanel.Children.Clear();

            if (!res.Success)
            {
                errorText.Text = res.Error ?? "Failed to search channels.";
                errorText.Visibility = Visibility.Visible;
                return;
            }

            if (res.Channels is null || res.Channels.Count == 0)
            {
                var empty = new TextBlock
                {
                    Text = "No public channels found.",
                    FontSize = 14,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 28, 0, 0)
                };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
                listPanel.Children.Add(empty);
                return;
            }

            foreach (var ch in res.Channels)
            {
                PublicChannelDto channel = ch;

                var card = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 12, 14, 12),
                    Margin = new Thickness(0, 0, 0, 8)
                };
                card.SetResourceReference(Border.BackgroundProperty, "Brush381019");
                card.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var icon = new Wpf.Ui.Controls.SymbolIcon
                {
                    Symbol = Wpf.Ui.Controls.SymbolRegular.Megaphone24,
                    FontSize = 22,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 12, 0)
                };
                icon.SetResourceReference(Control.ForegroundProperty, "BrushF04B70");
                Grid.SetColumn(icon, 0);
                row.Children.Add(icon);

                var infoStack = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand
                };
                infoStack.MouseLeftButtonUp += async (_, args) =>
                {
                    args.Handled = true;
                    dialog.Close();
                    await OpenChannelPreviewAsync(channel);
                };

                var nameTb = new TextBlock
                {
                    Text = ch.Title,
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                nameTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

                var subWord = ch.SubscribersCount == 1 ? "subscriber" : "subscribers";
                var metaTb = new TextBlock
                {
                    Text = $"{ch.SubscribersCount} {subWord}" + (ch.CommentsEnabled ? " • Comments on" : ""),
                    FontSize = 12,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                metaTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

                infoStack.Children.Add(nameTb);
                infoStack.Children.Add(metaTb);
                Grid.SetColumn(infoStack, 1);
                row.Children.Add(infoStack);

                var actionsStack = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 0, 0)
                };

                if (!ch.IsSubscribed)
                {
                    var previewBtn = CreateRoundedActionButton("Preview", isPrimary: false, height: 34, padding: new Thickness(12, 0, 12, 0));
                    previewBtn.Margin = new Thickness(0, 0, 6, 0);
                    previewBtn.Click += async (_, _) =>
                    {
                        dialog.Close();
                        await OpenChannelPreviewAsync(channel);
                    };
                    actionsStack.Children.Add(previewBtn);
                }

                var actionBtn = CreateRoundedActionButton(
                    ch.IsSubscribed ? "Open" : "Subscribe",
                    isPrimary: !ch.IsSubscribed,
                    height: 34,
                    padding: new Thickness(14, 0, 14, 0));

                actionBtn.Click += async (_, _) =>
                {
                    actionBtn.IsEnabled = false;
                    errorText.Visibility = Visibility.Collapsed;

                    if (channel.IsSubscribed)
                    {
                        var existing = chats.FirstOrDefault(x => x.ChatId == channel.ChatId);
                        if (existing == null)
                        {
                            await LoadChatsAsync();
                            existing = chats.FirstOrDefault(x => x.ChatId == channel.ChatId);
                        }

                        if (existing != null)
                        {
                            if (currentChatFilter != "All" && currentChatFilter != "Channels")
                                currentChatFilter = "Channels";
                            ChatSearch.Text = string.Empty;
                            RefreshChats();
                            ChatList.SelectedItem = existing;
                        }

                        dialog.Close();
                        return;
                    }

                    var subRes = await UchatClientService.Instance.SubscribeChannelAsync(channel.ChatId);
                    if (!subRes.Success || subRes.Chat is null)
                    {
                        errorText.Text = subRes.Error ?? "Failed to subscribe.";
                        errorText.Visibility = Visibility.Visible;
                        actionBtn.IsEnabled = true;
                        return;
                    }

                    var c = subRes.Chat;
                    var entry = chats.FirstOrDefault(x => x.ChatId == c.Id);
                    if (entry == null)
                    {
                        entry = new ChatEntry
                        {
                            Id = c.Id,
                            ChatId = c.Id,
                            Name = c.Title,
                            Type = "Channel",
                            Role = c.Role,
                            LastMessageAtLocal = c.LastMessageAtUtc?.ToLocalTime(),
                            CommentsEnabled = c.CommentsEnabled,
                            IsPublic = c.IsPublic
                        };
                        chats.Insert(0, entry);
                    }

                    if (currentChatFilter != "All" && currentChatFilter != "Channels")
                        currentChatFilter = "Channels";
                    ChatSearch.Text = string.Empty;
                    RefreshChats();
                    ChatList.SelectedItem = entry;
                    dialog.Close();
                };

                actionsStack.Children.Add(actionBtn);
                Grid.SetColumn(actionsStack, 2);
                row.Children.Add(actionsStack);

                card.Child = row;
                listPanel.Children.Add(card);
            }
        }

        var debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        debounceTimer.Tick += async (_, _) =>
        {
            debounceTimer.Stop();
            await LoadChannelsAsync(searchInput.Text);
        };

        searchInput.TextChanged += (_, _) =>
        {
            debounceTimer.Stop();
            debounceTimer.Start();
        };

        searchInput.KeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                debounceTimer.Stop();
                await LoadChannelsAsync(searchInput.Text);
            }
        };

        dialog.Closed += (_, _) => debounceTimer.Stop();

        dialog.Loaded += async (_, _) =>
        {
            searchInput.Focus();
            await LoadChannelsAsync(null);
        };

        dialog.ShowDialog();
    }
}