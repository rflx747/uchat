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
                _ = ShowSharedMediaDialogAsync(selectedChat);
                break;

            case "Files":
                _ = ShowSharedAttachmentsDialogAsync(selectedChat, false);
                break;

            case "Links":
                _ = ShowSharedLinksDialogAsync(selectedChat);
                break;

            case "Voice":
                _ = ShowSharedVoiceDialogAsync(selectedChat);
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
                    me);
                item.IsBlockedAuthor = !isMine && UchatClientService.Instance.IsUserBlocked(m.Sender);
                chat.Messages.Add(item);
            }
            RefreshDateSeparators(chat);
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
         .Where(m => m.HasAttachment && m.IsMedia == mediaOnly && !m.IsVoiceAttachment)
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

}
