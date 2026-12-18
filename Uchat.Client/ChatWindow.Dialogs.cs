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

    private readonly Dictionary<int, System.Windows.Media.Imaging.BitmapSource> _videoThumbCache = new();

    private static bool IsVideoFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return false;

        string ext = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
        return ext is ".mp4" or ".mov" or ".mkv" or ".avi" or ".webm" or ".wmv" or ".m4v";
    }

    private async Task ShowSharedMediaDialogAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        await EnsureChatHistoryLoadedAsync(chat);

        var items = chat.Messages
            .Where(m => m.HasAttachment && m.IsMedia)
            .OrderByDescending(m => m.SentAt)
            .ToList();

        var imageItems = items
            .Where(m => m.IsImageAttachment && m.MessageId > 0)
            .ToList();

        int photoCount = items.Count(m => m.IsImageAttachment);
        int videoCount = items.Count(m => IsVideoFile(m.AttachmentName));
        int otherCount = items.Count - photoCount - videoCount;

        var countParts = new List<string>();
        if (photoCount > 0)
            countParts.Add(photoCount == 1 ? "1 photo" : $"{photoCount} photos");
        if (videoCount > 0)
            countParts.Add(videoCount == 1 ? "1 video" : $"{videoCount} videos");
        if (otherCount > 0)
            countParts.Add(otherCount == 1 ? "1 item" : $"{otherCount} items");

        string subtitle = countParts.Count == 0
            ? chat.Name
            : $"{chat.Name} • {string.Join(", ", countParts)}";

        var dialog = CreateChatDialog("Media", subtitle, out var panel);
        dialog.Width = 540;
        dialog.Height = 560;

        bool isClosed = false;
        dialog.Closed += (_, _) => isClosed = true;

        if (items.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "No shared media yet.",
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                FontSize = 15,
                Margin = new Thickness(0, 80, 0, 80)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
            panel.Children.Add(empty);
        }
        else
        {
            var gridPanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left
            };

            var scroll = new ScrollViewer
            {
                Height = 370,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = gridPanel
            };

            var pendingLoads = new List<(ChatMessageItem Message, System.Windows.Shapes.Rectangle Rect, FrameworkElement Placeholder, bool IsVideo)>();

            foreach (var item in items)
            {
                bool isVideo = !item.IsImageAttachment && IsVideoFile(item.AttachmentName);

                var tile = new Border
                {
                    Width = 148,
                    Height = 148,
                    Margin = new Thickness(4),
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = $"{item.AttachmentName}\n{item.Sender} • {item.SentAt:dd.MM.yyyy HH:mm}"
                };
                tile.SetResourceReference(Border.BackgroundProperty, "Brush381019");
                tile.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

                tile.MouseEnter += (_, _) => tile.SetResourceReference(Border.BorderBrushProperty, "BrushF04B70");
                tile.MouseLeave += (_, _) => tile.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

                var tileGrid = new Grid();

                var dateBadge = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(165, 24, 3, 7)),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(0, 0, 6, 6),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    IsHitTestVisible = false,
                    Child = new TextBlock
                    {
                        Text = item.SentAt.ToString("dd.MM"),
                        FontSize = 11,
                        Foreground = Brushes.White
                    }
                };

                if (item.IsImageAttachment)
                {
                    var previewRect = new System.Windows.Shapes.Rectangle
                    {
                        RadiusX = 9,
                        RadiusY = 9,
                        Visibility = Visibility.Collapsed
                    };
                    RenderOptions.SetBitmapScalingMode(previewRect, BitmapScalingMode.HighQuality);

                    var placeholder = new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    var icon = new Wpf.Ui.Controls.SymbolIcon
                    {
                        Symbol = Wpf.Ui.Controls.SymbolRegular.Image24,
                        FontSize = 26,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    icon.SetResourceReference(Control.ForegroundProperty, "BrushC6A4AD");
                    placeholder.Children.Add(icon);

                    var existingBitmap = item.InlineImage
                        ?? (_imageCache.TryGetValue(item.MessageId, out var cached) ? cached : null);

                    if (existingBitmap != null)
                    {
                        previewRect.Fill = new ImageBrush(existingBitmap) { Stretch = Stretch.UniformToFill };
                        previewRect.Visibility = Visibility.Visible;
                        placeholder.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        pendingLoads.Add((item, previewRect, placeholder, false));
                    }

                    tileGrid.Children.Add(placeholder);
                    tileGrid.Children.Add(previewRect);
                    tileGrid.Children.Add(dateBadge);

                    var targetItem = item;
                    tile.MouseLeftButtonUp += async (_, e) =>
                    {
                        e.Handled = true;
                        await ShowImagePreviewAsync(
                            chatId,
                            targetItem.MessageId,
                            targetItem.AttachmentName ?? "image",
                            imageItems,
                            dialog);
                    };
                }
                else if (isVideo)
                {
                    var previewRect = new System.Windows.Shapes.Rectangle
                    {
                        RadiusX = 9,
                        RadiusY = 9,
                        Visibility = Visibility.Collapsed
                    };
                    RenderOptions.SetBitmapScalingMode(previewRect, BitmapScalingMode.HighQuality);

                    var placeholder = new TextBlock
                    {
                        Text = item.AttachmentName ?? "Video",
                        FontSize = 11,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(8, 0, 8, 28)
                    };
                    placeholder.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

                    if (_videoThumbCache.TryGetValue(item.MessageId, out var cachedThumb))
                    {
                        previewRect.Fill = new ImageBrush(cachedThumb) { Stretch = Stretch.UniformToFill };
                        previewRect.Visibility = Visibility.Visible;
                        placeholder.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        pendingLoads.Add((item, previewRect, placeholder, true));
                    }

                    var playBadge = new Border
                    {
                        Width = 42,
                        Height = 42,
                        CornerRadius = new CornerRadius(21),
                        Background = new SolidColorBrush(Color.FromArgb(175, 24, 3, 7)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(190, 255, 245, 246)),
                        BorderThickness = new Thickness(1.2),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        IsHitTestVisible = false,
                        Child = new TextBlock
                        {
                            Text = "▶",
                            FontSize = 15,
                            Foreground = Brushes.White,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(3, 0, 0, 0)
                        }
                    };

                    string extLabel = System.IO.Path.GetExtension(item.AttachmentName ?? "")
                        .TrimStart('.')
                        .ToUpperInvariant();
                    if (string.IsNullOrEmpty(extLabel))
                        extLabel = "VIDEO";

                    var videoBadge = new Border
                    {
                        Background = new SolidColorBrush(Color.FromArgb(175, 24, 3, 7)),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(6, 2, 6, 2),
                        Margin = new Thickness(6, 6, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                        IsHitTestVisible = false,
                        Child = new TextBlock
                        {
                            Text = extLabel,
                            FontSize = 10,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Brushes.White
                        }
                    };

                    tileGrid.Children.Add(placeholder);
                    tileGrid.Children.Add(previewRect);
                    tileGrid.Children.Add(playBadge);
                    tileGrid.Children.Add(videoBadge);
                    tileGrid.Children.Add(dateBadge);

                    var targetItem = item;
                    tile.MouseLeftButtonUp += async (_, e) =>
                    {
                        e.Handled = true;
                        string fileName = targetItem.AttachmentName ?? "video.mp4";
                        string cachedPath = GetCachedDownloadPath(targetItem.MessageId, fileName);
                        if (System.IO.File.Exists(cachedPath))
                        {
                            try
                            {
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                                {
                                    FileName = cachedPath,
                                    UseShellExecute = true
                                });
                                return;
                            }
                            catch
                            {
                            }
                        }

                        await OpenAttachmentAsync(chatId, targetItem.MessageId, fileName);
                    };
                }
                else
                {
                    var fallback = new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(10)
                    };
                    var icon = new Wpf.Ui.Controls.SymbolIcon
                    {
                        Symbol = Wpf.Ui.Controls.SymbolRegular.Document24,
                        FontSize = 28,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    icon.SetResourceReference(Control.ForegroundProperty, "BrushF04B70");

                    var name = new TextBlock
                    {
                        Text = item.AttachmentName ?? "File",
                        FontSize = 12,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 8, 0, 0)
                    };
                    name.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

                    fallback.Children.Add(icon);
                    fallback.Children.Add(name);
                    tileGrid.Children.Add(fallback);
                    tileGrid.Children.Add(dateBadge);

                    var targetItem = item;
                    tile.MouseLeftButtonUp += async (_, e) =>
                    {
                        e.Handled = true;
                        await OpenAttachmentAsync(chatId, targetItem.MessageId, targetItem.AttachmentName ?? "file");
                    };
                }

                tile.Child = tileGrid;
                gridPanel.Children.Add(tile);
            }

            panel.Children.Add(scroll);

            if (pendingLoads.Count > 0)
            {
                dialog.Loaded += async (_, _) =>
                {
                    using var gate = new System.Threading.SemaphoreSlim(4);
                    var tasks = pendingLoads.Select(async entry =>
                    {
                        await gate.WaitAsync();
                        try
                        {
                            if (isClosed)
                                return;

                            System.Windows.Media.Imaging.BitmapSource? bitmap = entry.IsVideo
                                ? await LoadOrDownloadVideoThumbnailAsync(chatId, entry.Message.MessageId, entry.Message.AttachmentName ?? "video.mp4")
                                : await LoadOrDownloadImageAsync(chatId, entry.Message.MessageId);

                            if (isClosed || bitmap == null)
                                return;

                            if (!entry.IsVideo && bitmap is System.Windows.Media.Imaging.BitmapImage bmp && !entry.Message.HasInlineImage)
                            {
                                entry.Message.InlineImage = bmp;
                                entry.Message.InlineImageFailed = false;
                            }

                            entry.Rect.Fill = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
                            entry.Rect.Visibility = Visibility.Visible;
                            entry.Placeholder.Visibility = Visibility.Collapsed;
                        }
                        finally
                        {
                            gate.Release();
                        }
                    });

                    await Task.WhenAll(tasks);
                };
            }
        }

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };

        var closeBtn = CreateDialogButton("Close", true);
        closeBtn.IsCancel = true;
        footer.Children.Add(closeBtn);
        panel.Children.Add(footer);

        dialog.ShowDialog();
    }

    private static string GetCachedDownloadPath(int messageId, string fileName)
    {
        string downloadsDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lumio",
            "Downloads");
        System.IO.Directory.CreateDirectory(downloadsDir);

        string safeName = System.IO.Path.GetFileName(fileName);
        return System.IO.Path.Combine(downloadsDir, $"{messageId}_{safeName}");
    }

    private async Task<System.Windows.Media.Imaging.BitmapSource?> LoadOrDownloadVideoThumbnailAsync(
        int chatId,
        int messageId,
        string fileName)
    {
        if (_videoThumbCache.TryGetValue(messageId, out var cached))
            return cached;

        string targetPath = GetCachedDownloadPath(messageId, fileName);

        if (!System.IO.File.Exists(targetPath))
        {
            var res = await UchatClientService.Instance.DownloadFileAsync(chatId, messageId);
            if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
                return null;

            try
            {
                targetPath = GetCachedDownloadPath(messageId, res.FileName ?? fileName);
                string base64 = res.Base64Data;
                await Task.Run(() =>
                {
                    byte[] bytes = Convert.FromBase64String(base64);
                    System.IO.File.WriteAllBytes(targetPath, bytes);
                });
            }
            catch
            {
                return null;
            }
        }

        var thumb = await ExtractVideoThumbnailAsync(targetPath);
        if (thumb != null)
            _videoThumbCache[messageId] = thumb;

        return thumb;
    }

    private static Task<System.Windows.Media.Imaging.BitmapSource?> ExtractVideoThumbnailAsync(string filePath)
    {
        var tcs = new TaskCompletionSource<System.Windows.Media.Imaging.BitmapSource?>();
        var thread = new System.Threading.Thread(() =>
        {
            IShellItemImageFactory? factory = null;
            try
            {
                Guid iid = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                int hr = SHCreateItemFromParsingName(filePath, IntPtr.Zero, ref iid, out factory);
                if (hr != 0 || factory == null)
                {
                    tcs.TrySetResult(null);
                    return;
                }

                hr = factory.GetImage(new NativeSize { Width = 320, Height = 320 }, 0x09, out IntPtr hBitmap);
                if (hr != 0 || hBitmap == IntPtr.Zero)
                {
                    tcs.TrySetResult(null);
                    return;
                }

                try
                {
                    var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    tcs.TrySetResult(source);
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
            catch
            {
                tcs.TrySetResult(null);
            }
            finally
            {
                if (factory != null)
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(factory);
            }
        })
        {
            IsBackground = true
        };

        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [System.Runtime.InteropServices.PreserveSig]
        int GetImage(NativeSize size, int flags, out IntPtr phbm);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        ref Guid riid,
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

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

    private bool ConfirmRemoveMemberDialog(string username, string groupName)
    {
        var dialog = CreateChatDialog(
            "Remove member?",
            $"Are you sure you want to remove {username} from {groupName}?",
            out var panel);

        dialog.Width = 380;
        dialog.MinWidth = 0;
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

        var warning = new TextBlock
        {
            Text = "They will lose access to this group chat immediately.",
            Foreground = DialogBrush("BrushF54976", "#F54976"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 20)
        };

        panel.Children.Add(warning);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        bool confirmed = false;

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var remove = CreateDialogButton("Remove", danger: true);
        remove.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(remove);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
        return confirmed;
    }

    private bool ConfirmMakeAdminDialog(string username, string groupName, string roleLabel)
    {
        var article = string.Equals(roleLabel, "Admin", StringComparison.OrdinalIgnoreCase) ? "an" : "a";

        var dialog = CreateChatDialog(
            $"Make {roleLabel}?",
            $"Are you sure you want to make {username} {article} {roleLabel} in {groupName}?",
            out var panel);

        dialog.Width = 380;
        dialog.MinWidth = 0;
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

        var warning = new TextBlock
        {
            Text = "They will be able to manage members, group settings, and tasks. This action cannot be undone.",
            Foreground = DialogBrush("BrushE54876", "#E54876"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 20)
        };

        panel.Children.Add(warning);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        bool confirmed = false;

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var confirm = CreateDialogButton($"Make {roleLabel}", true);
        confirm.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
        return confirmed;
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

    private async Task ShowGroupMembersDialogAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        var (membersTitle, loadingLabel, addBtnLabel) = chat.Type switch
        {
            "Channel" => ("Subscribers", "Loading subscribers...", "Add subscriber"),
            "Study group" => ("Students", "Loading students...", "Add student"),
            _ => ("Members", "Loading members...", "Add member")
        };

        var dialog = CreateChatDialog(membersTitle, chat.Name, out var panel);
        dialog.Height = 420;
        dialog.Width = 480;
        var statusText = new TextBlock
        {
            Text = loadingLabel,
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

        var addBtn = CreateDialogButton(addBtnLabel, true);
        addBtn.Click += (_, _) =>
        {
            dialog.Close();
            ShowAddMemberDialog(chat);
        };

        var closeBtn = CreateDialogButton("Close", false);
        closeBtn.IsCancel = true;

        addBtn.Visibility = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
        buttons.Children.Add(addBtn);
        buttons.Children.Add(closeBtn);
        panel.Children.Add(buttons);

        async Task LoadMembersAsync()
        {
            var res = await UchatClientService.Instance.GetGroupMembersAsync(chatId);
            if (!res.Success || res.Members is null)
            {
                statusText.Text = res.Error ?? "Failed to load members.";
                return;
            }

            statusText.Visibility = Visibility.Collapsed;
            membersList.Visibility = Visibility.Visible;

            bool currentUserIsAdmin = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase);
            int? currentUserId = UchatClientService.Instance.CurrentUserId;

            addBtn.Visibility = currentUserIsAdmin ? Visibility.Visible : Visibility.Collapsed;
            membersList.Items.Clear();
            foreach (var m in res.Members)
            {
                var row = new Border
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    CornerRadius = new CornerRadius(8)
                };
                row.SetResourceReference(Border.BackgroundProperty, "Brush381019");

                var isAdmin = string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase);
                var roleLabel = GetRoleDisplayName(m.Role, chat.Type);

                var rowGrid = new Grid();

                var leftStack = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var statusDot = new System.Windows.Shapes.Ellipse
                {
                    Width = 9,
                    Height = 9,
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Fill = StatusStyle.DotBrush(m.IsOnline, m.Status),
                    ToolTip = StatusStyle.Label(m.IsOnline, m.Status)
                };
                leftStack.Children.Add(statusDot);

                var nameBlock = new TextBlock
                {
                    Text = m.Username,
                    FontSize = 14,
                    FontWeight = FontWeights.Medium,
                    Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6"),
                    VerticalAlignment = VerticalAlignment.Center
                };

                var roleText = new TextBlock
                {
                    Text = roleLabel,
                    FontSize = 11,
                    FontWeight = isAdmin ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isAdmin
                        ? Brushes.White
                        : DialogBrush("BrushFFF5F6", "#FFF5F6"),
                    VerticalAlignment = VerticalAlignment.Center
                };

                var roleBadge = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = isAdmin
                        ? DialogBrush("Brush900D30", "#900D30")
                        : DialogBrush("Brush591426", "#591426"),
                    BorderThickness = isAdmin ? new Thickness(0) : new Thickness(1),
                    BorderBrush = isAdmin
                        ? Brushes.Transparent
                        : DialogBrush("Brush65303D", "#65303D"),
                    Child = roleText
                };

                leftStack.Children.Add(nameBlock);
                leftStack.Children.Add(roleBadge);

                var rightStack = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var dateBlock = new TextBlock
                {
                    Text = m.JoinedAtUtc.ToLocalTime().ToString("dd.MM HH:mm"),
                    FontSize = 12,
                    Foreground = DialogBrush("BrushC6A4AD", "#C6A4AD"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                rightStack.Children.Add(dateBlock);

                if (currentUserIsAdmin && m.UserId != currentUserId && !isAdmin)
                {
                    var member = m;
                    var rowBorder = row;
                    var makeRoleLabel = chat.Type == "Study group" ? "Make Teacher" : "Make Admin";

                    var makeAdminBtn = new System.Windows.Controls.Button
                    {
                        Content = makeRoleLabel,
                        FontSize = 12,
                        Padding = new Thickness(8, 5, 8, 5),
                        Margin = new Thickness(10, 0, 0, 0),
                        Background = DialogBrush("Brush900D30", "#900D30"),
                        Foreground = Brushes.White,
                        BorderBrush = DialogBrush("Brush900D30", "#900D30"),
                        BorderThickness = new Thickness(1),
                        Cursor = System.Windows.Input.Cursors.Hand,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    var removeBtn = new System.Windows.Controls.Button
                    {
                        Content = "Remove",
                        FontSize = 12,
                        Padding = new Thickness(8, 5, 8, 5),
                        Margin = new Thickness(6, 0, 0, 0),
                        Background = DangerBg,
                        Foreground = Brushes.White,
                        BorderBrush = DangerBorder,
                        BorderThickness = new Thickness(1),
                        Cursor = System.Windows.Input.Cursors.Hand,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    makeAdminBtn.Click += async (_, _) =>
                    {
                        var newRoleLabel = GetRoleDisplayName("Admin", chat.Type);
                        if (!ConfirmMakeAdminDialog(member.Username, chat.Name, newRoleLabel))
                            return;
                        makeAdminBtn.IsEnabled = false;
                        removeBtn.IsEnabled = false;

                        var roleRes = await UchatClientService.Instance.UpdateMemberRoleAsync(chat.Id, member.UserId, "Admin");
                        if (!roleRes.Success)
                        {
                            makeAdminBtn.IsEnabled = true;
                            removeBtn.IsEnabled = true;
                            ShowError(roleRes.Error ?? "Failed to update role.");
                            return;
                        }

                        var newLabel = GetRoleDisplayName("Admin", chat.Type);
                        roleText.Text = newLabel;
                        roleText.Foreground = Brushes.White;
                        roleText.FontWeight = FontWeights.SemiBold;
                        roleBadge.Background = DialogBrush("Brush900D30", "#900D30");
                        roleBadge.BorderThickness = new Thickness(0);

                        rightStack.Children.Remove(makeAdminBtn);
                        rightStack.Children.Remove(removeBtn);
                        ShowCompactToast($"{member.Username} is now {newLabel}");
                    };

                    removeBtn.Click += async (_, _) =>
                    {
                        if (!ConfirmRemoveMemberDialog(member.Username, chat.Name))
                            return;

                        removeBtn.IsEnabled = false;
                        var removeRes = await UchatClientService.Instance.RemoveGroupMemberAsync(chat.Id, member.UserId);
                        if (!removeRes.Success)
                        {
                            removeBtn.IsEnabled = true;
                            ShowError(removeRes.Error ?? "Failed to remove member.");
                            return;
                        }

                        membersList.Items.Remove(rowBorder);
                    };

                    rightStack.Children.Add(makeAdminBtn);
                    rightStack.Children.Add(removeBtn);
                }

                rowGrid.Children.Add(leftStack);
                rowGrid.Children.Add(rightStack);
                row.Child = rowGrid;

                membersList.Items.Add(row);
            }
        }

        void OnRoleUpdated(MemberRoleUpdatedDto dto)
        {
            if (dto.ChatId != chatId)
                return;

            Dispatcher.InvokeAsync(async () =>
            {
                if (dto.TargetUserId == UchatClientService.Instance.CurrentUserId)
                    chat.Role = dto.Role;

                await LoadMembersAsync();
            });
        }

        dialog.Loaded += async (_, _) =>
        {
            UchatClientService.Instance.MemberRoleUpdated += OnRoleUpdated;
            await LoadMembersAsync();
        };

        dialog.Closed += (_, _) =>
        {
            UchatClientService.Instance.MemberRoleUpdated -= OnRoleUpdated;
        };

        dialog.ShowDialog();
    }

    private void ShowAddMemberDialog(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        var (addTitle, addError) = chat.Type switch
        {
            "Channel" => ("Add subscriber", "Failed to add subscriber."),
            "Study group" => ("Add student", "Failed to add student."),
            _ => ("Add member", "Failed to add member.")
        };

        var dialog = CreateChatDialog(
            addTitle,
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
                    errorText.Text = res.Error ?? addError;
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

    private void ShowLeaveGroupDialog(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        bool isChannel = chat.Type == "Channel";
        var isAdmin = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase);
        var entityWord = isChannel ? "channel" : "group";
        var memberWord = isChannel ? "subscriber" : "member";
        var subtitle = isAdmin
            ? $"Leave \"{chat.Name}\"? Admin role will pass to the next {memberWord} (or the {entityWord} will be deleted if you are the last {memberWord})."
            : $"Are you sure you want to leave \"{chat.Name}\"?";

        var dialog = CreateChatDialog(isChannel ? "Leave channel" : "Leave group", subtitle, out var panel);
        var errorText = new TextBlock
        {
            FontSize = 12,
            Foreground = DialogBrush("BrushF04B70", "#F04B70"),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 10)
        };
        panel.Children.Add(errorText);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var leave = CreateDialogButton("Leave", danger: true);
        leave.Click += async (_, _) =>
        {
            errorText.Visibility = Visibility.Collapsed;
            leave.IsEnabled = false;

            try
            {
                var res = await UchatClientService.Instance.LeaveGroupAsync(chatId);
                if (!res.Success)
                {
                    errorText.Text = res.Error ?? "Failed to leave group.";
                    errorText.Visibility = Visibility.Visible;
                    return;
                }

                RemoveChatFromUi(chatId);
                dialog.Close();
            }
            finally
            {
                leave.IsEnabled = true;
            }
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(leave);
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

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"
    };

    private const int MaxCachedImages = 20;
    private readonly Dictionary<int, System.Windows.Media.Imaging.BitmapImage> _imageCache = new();
    private readonly Queue<int> _imageCacheOrder = new();

    private void CacheImage(int messageId, System.Windows.Media.Imaging.BitmapImage bitmap)
    {
        if (_imageCache.ContainsKey(messageId))
            return;

        while (_imageCacheOrder.Count >= MaxCachedImages)
        {
            int oldestId = _imageCacheOrder.Dequeue();
            _imageCache.Remove(oldestId);
        }

        _imageCache[messageId] = bitmap;
        _imageCacheOrder.Enqueue(messageId);
    }

    private void RemoveCachedImage(int messageId)
    {
        if (messageId > 0)
            _imageCache.Remove(messageId);
    }

    private void ClearImageCache()
    {
        _imageCache.Clear();
        _imageCacheOrder.Clear();
    }

    private static bool IsImageFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return false;

        var ext = System.IO.Path.GetExtension(fileName);
        return !string.IsNullOrEmpty(ext) && ImageExtensions.Contains(ext);
    }

    private readonly System.Threading.SemaphoreSlim _inlineMediaGate = new(3);
    private readonly Dictionary<int, Task<System.Windows.Media.Imaging.BitmapImage?>> _loadingInlineImageTasks = new();

    private static string GetImageDiskCachePath(int messageId)
    {
        string dir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lumio",
            "ImageCache");
        System.IO.Directory.CreateDirectory(dir);
        return System.IO.Path.Combine(dir, $"{messageId}.cache");
    }

    private static System.Windows.Media.Imaging.BitmapImage DecodeFrozenBitmap(byte[] bytes, int? decodePixelWidth = null)
    {
        using var ms = new System.IO.MemoryStream(bytes);
        var bitmap = new System.Windows.Media.Imaging.BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        if (decodePixelWidth.HasValue)
            bitmap.DecodePixelWidth = decodePixelWidth.Value;
        bitmap.StreamSource = ms;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private async Task<System.Windows.Media.Imaging.BitmapImage?> LoadOrDownloadImageAsync(
        int chatId,
        int messageId,
        int? decodePixelWidth = 800)
    {
        string cachePath = GetImageDiskCachePath(messageId);
        System.Windows.Media.Imaging.BitmapImage? bitmap = null;

        if (System.IO.File.Exists(cachePath))
        {
            bitmap = await Task.Run(() =>
            {
                try
                {
                    byte[] diskBytes = System.IO.File.ReadAllBytes(cachePath);
                    return DecodeFrozenBitmap(diskBytes, decodePixelWidth);
                }
                catch
                {
                    return null;
                }
            });
        }

        if (bitmap == null)
        {
            var res = await UchatClientService.Instance.DownloadFileAsync(chatId, messageId);
            if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
                return null;

            bitmap = await Task.Run(() =>
            {
                byte[] bytes = Convert.FromBase64String(res.Base64Data);
                try
                {
                    System.IO.File.WriteAllBytes(cachePath, bytes);
                }
                catch
                {
                }

                return DecodeFrozenBitmap(bytes, decodePixelWidth);
            });
        }

        if (bitmap != null && decodePixelWidth.HasValue)
            CacheImage(messageId, bitmap);

        return bitmap;
    }

    private readonly Dictionary<int, Task<System.Windows.Media.Imaging.BitmapSource?>> _loadingVideoThumbTasks = new();

    private async Task EnsureInlineImageLoadedAsync(ChatMessageItem message)
    {
        if (message.IsVideoAttachment)
        {
            await EnsureInlineVideoThumbnailLoadedAsync(message);
            return;
        }

        if (!message.IsImageAttachment || message.MessageId <= 0 || message.HasInlineImage)
            return;

        if (_imageCache.TryGetValue(message.MessageId, out var cached))
        {
            message.InlineImage = cached;
            message.InlineImageFailed = false;
            return;
        }

        if (selectedChat?.ChatId is not int chatId)
            return;

        message.IsImageLoading = true;
        message.InlineImageFailed = false;

        Task<System.Windows.Media.Imaging.BitmapImage?>? loadTask = null;

        await _inlineMediaGate.WaitAsync();
        try
        {
            if (selectedChat?.ChatId != chatId || message.HasInlineImage)
                return;

            if (!_loadingInlineImageTasks.TryGetValue(message.MessageId, out loadTask))
            {
                loadTask = LoadOrDownloadImageAsync(chatId, message.MessageId);
                _loadingInlineImageTasks[message.MessageId] = loadTask;
            }

            var bitmap = await loadTask;
            if (bitmap == null)
            {
                message.InlineImageFailed = true;
                return;
            }

            message.InlineImage = bitmap;
            message.InlineImageFailed = false;

            if (_isUserNearBottom && selectedChat?.ChatId == chatId)
                ScrollMessagesToEnd();
        }
        catch
        {
            message.InlineImageFailed = true;
        }
        finally
        {
            _inlineMediaGate.Release();
            message.IsImageLoading = false;
            if (loadTask != null && _loadingInlineImageTasks.TryGetValue(message.MessageId, out var current) && ReferenceEquals(current, loadTask))
                _loadingInlineImageTasks.Remove(message.MessageId);
        }
    }

    private async Task EnsureInlineVideoThumbnailLoadedAsync(ChatMessageItem message)
    {
        if (!message.IsVideoAttachment || message.MessageId <= 0 || message.HasInlineImage)
            return;

        if (_videoThumbCache.TryGetValue(message.MessageId, out var cached))
        {
            message.InlineImage = cached;
            message.InlineImageFailed = false;
            return;
        }

        if (selectedChat?.ChatId is not int chatId)
            return;

        message.IsImageLoading = true;
        message.InlineImageFailed = false;

        Task<System.Windows.Media.Imaging.BitmapSource?>? loadTask = null;

        await _inlineMediaGate.WaitAsync();
        try
        {
            if (selectedChat?.ChatId != chatId || message.HasInlineImage)
                return;

            if (!_loadingVideoThumbTasks.TryGetValue(message.MessageId, out loadTask))
            {
                loadTask = LoadOrDownloadVideoThumbnailAsync(chatId, message.MessageId, message.AttachmentName ?? "video.mp4");
                _loadingVideoThumbTasks[message.MessageId] = loadTask;
            }

            var thumb = await loadTask;
            if (thumb == null)
            {
                message.InlineImageFailed = true;
                return;
            }

            message.InlineImage = thumb;
            message.InlineImageFailed = false;

            if (_isUserNearBottom && selectedChat?.ChatId == chatId)
                ScrollMessagesToEnd();
        }
        catch
        {
            message.InlineImageFailed = true;
        }
        finally
        {
            _inlineMediaGate.Release();
            message.IsImageLoading = false;
            if (loadTask != null && _loadingVideoThumbTasks.TryGetValue(message.MessageId, out var current) && ReferenceEquals(current, loadTask))
                _loadingVideoThumbTasks.Remove(message.MessageId);
        }
    }

    private async Task ShowImagePreviewAsync(
        int chatId,
        int messageId,
        string fileName,
        IReadOnlyList<ChatMessageItem>? galleryItems = null,
        Window? ownerWindow = null)
    {
        var host = Content as FrameworkElement ?? this;
        var topLeftPx = host.PointToScreen(new System.Windows.Point(0, 0));
        var source = PresentationSource.FromVisual(this);
        var transform = source?.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity;
        var topLeft = transform.Transform(topLeftPx);

        var gallery = galleryItems != null
            ? galleryItems.ToList()
            : selectedChat?.Messages
                .Where(m => m.IsImageAttachment && m.MessageId > 0)
                .ToList() ?? new List<ChatMessageItem>();

        int currentIndex = gallery.FindIndex(m => m.MessageId == messageId);
        int currentMessageId = messageId;
        string currentFileName = fileName;

        var overlayBaseBg = DialogBrush("Brush26060D", "#26060D");
        Brush overlayBg = overlayBaseBg is SolidColorBrush scb
            ? new SolidColorBrush(Color.FromArgb(205, scb.Color.R, scb.Color.G, scb.Color.B))
            : new SolidColorBrush(Color.FromArgb(205, 0, 0, 0));

        var overlay = new Window
        {
            Owner = ownerWindow ?? this,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            AllowsTransparency = true,
            Background = overlayBg,
            ShowInTaskbar = false,
            Left = topLeft.X,
            Top = topLeft.Y,
            Width = host.ActualWidth,
            Height = host.ActualHeight
        };


        var root = new Grid
        {
            Background = Brushes.Transparent
        };

        root.MouseLeftButtonDown += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, root))
                overlay.Close();
        };

        var topBar = new Border
        {
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(20, 14, 20, 14),
            Background = Brushes.Transparent
        };

        var topGrid = new Grid();
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        var titleText = new TextBlock
        {
            Text = fileName,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6"),
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var subtitleText = new TextBlock
        {
            FontSize = 12,
            Foreground = DialogBrush("BrushC6A4AD", "#C6A4AD"),
            Margin = new Thickness(0, 2, 0, 0),
            Visibility = Visibility.Collapsed
        };

        titleStack.Children.Add(titleText);
        titleStack.Children.Add(subtitleText);
        Grid.SetColumn(titleStack, 0);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        var saveBtn = CreateDialogButton("Save", false);
        saveBtn.MinWidth = 80;
        saveBtn.Height = 34;
        saveBtn.Click += async (_, _) =>
        {
            saveBtn.IsEnabled = false;
            try
            {
                await SaveAttachmentAsync(chatId, currentMessageId, currentFileName);
            }
            finally
            {
                saveBtn.IsEnabled = true;
            }
        };

        var closeBtn = CreateDialogButton("Close", true);
        closeBtn.MinWidth = 80;
        closeBtn.Height = 34;
        closeBtn.Click += (_, _) => overlay.Close();

        actions.Children.Add(saveBtn);
        actions.Children.Add(closeBtn);
        Grid.SetColumn(actions, 1);

        topGrid.Children.Add(titleStack);
        topGrid.Children.Add(actions);
        topBar.Child = topGrid;

        var statusText = new TextBlock
        {
            Text = "Loading image...",
            FontSize = 16,
            Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var imageControl = new Image
        {
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(80, 75, 80, 30),
            Visibility = Visibility.Collapsed
        };

        RenderOptions.SetBitmapScalingMode(imageControl, BitmapScalingMode.HighQuality);

        Button CreateSideNavButton(string symbol, HorizontalAlignment align, string tooltip)
        {
            var baseBg = DialogBrush("Brush381019", "#381019");
            Brush navBg = baseBg is SolidColorBrush scb
                ? new SolidColorBrush(Color.FromArgb(140, scb.Color.R, scb.Color.G, scb.Color.B))
                : baseBg;

            var btn = new Button
            {
                Content = symbol,
                Width = 46,
                Height = 68,
                FontSize = 26,
                Padding = new Thickness(0, 0, 0, 4),
                HorizontalAlignment = align,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 16, 0),
                Background = navBg,
                Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6"),
                BorderBrush = DialogBrush("Brush65303D", "#65303D"),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = tooltip,
                Focusable = false,
                Visibility = gallery.Count > 1 && currentIndex >= 0
                    ? Visibility.Visible
                    : Visibility.Collapsed
            };
            return btn;
        }

        var prevBtn = CreateSideNavButton("‹", HorizontalAlignment.Left, "Previous photo (←)");
        var nextBtn = CreateSideNavButton("›", HorizontalAlignment.Right, "Next photo (→)");

        root.Children.Add(imageControl);
        root.Children.Add(statusText);
        root.Children.Add(prevBtn);
        root.Children.Add(nextBtn);
        root.Children.Add(topBar);
        overlay.Content = root;

        bool isClosed = false;
        int loadVersion = 0;
        overlay.Closed += (_, _) => isClosed = true;

        async Task LoadCurrentPhotoAsync()
        {
            int myVersion = ++loadVersion;

            if (currentIndex >= 0 && currentIndex < gallery.Count)
            {
                var item = gallery[currentIndex];
                currentMessageId = item.MessageId;
                currentFileName = item.AttachmentName ?? "image";
                titleText.Text = gallery.Count > 1
                    ? $"{currentIndex + 1} / {gallery.Count}  •  {currentFileName}"
                    : currentFileName;
                subtitleText.Text = $"{item.Sender} • {item.SentAt:dd.MM.yyyy HH:mm}";
                subtitleText.Visibility = Visibility.Visible;
            }
            else
            {
                titleText.Text = currentFileName;
                subtitleText.Visibility = Visibility.Collapsed;
            }

            if (_imageCache.TryGetValue(currentMessageId, out var cached))
            {
                imageControl.Source = cached;
                statusText.Visibility = Visibility.Collapsed;
                imageControl.Visibility = Visibility.Visible;
                return;
            }

            imageControl.Visibility = Visibility.Collapsed;
            statusText.Text = "Loading image...";
            statusText.Visibility = Visibility.Visible;

            var bitmap = await LoadOrDownloadImageAsync(chatId, currentMessageId);
            if (isClosed || myVersion != loadVersion)
                return;

            if (bitmap == null)
            {
                statusText.Text = "Failed to load image.";
                return;
            }

            var inlineMsg = selectedChat?.Messages.FirstOrDefault(m => m.MessageId == currentMessageId);
            if (inlineMsg != null && !inlineMsg.HasInlineImage)
            {
                inlineMsg.InlineImage = bitmap;
                inlineMsg.InlineImageFailed = false;
            }

            imageControl.Source = bitmap;
            statusText.Visibility = Visibility.Collapsed;
            imageControl.Visibility = Visibility.Visible;
        }

        void StepPhoto(int delta)
        {
            if (gallery.Count <= 1 || currentIndex < 0)
                return;

            currentIndex = (currentIndex + delta + gallery.Count) % gallery.Count;
            _ = LoadCurrentPhotoAsync();
        }

        prevBtn.Click += (_, _) => StepPhoto(-1);
        nextBtn.Click += (_, _) => StepPhoto(1);

        overlay.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                e.Handled = true;
                overlay.Close();
            }
            else if (e.Key == System.Windows.Input.Key.Left)
            {
                e.Handled = true;
                StepPhoto(-1);
            }
            else if (e.Key == System.Windows.Input.Key.Right)
            {
                e.Handled = true;
                StepPhoto(1);
            }
        };

        overlay.Loaded += async (_, _) =>
        {
            if (!isClosed)
                await LoadCurrentPhotoAsync();
        };

        overlay.ShowDialog();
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
        var dialog = CreateChatDialog("Forward message", preview, out var panel);
        dialog.Width = 420;
        dialog.Height = 440;

        var list = new ListBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            MaxHeight = 260
        };

        ChatEntry? chosenChat = null;

        foreach (var target in targets)
        {
            var row = new Border
            {
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 6),
                CornerRadius = new CornerRadius(8),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            row.SetResourceReference(Border.BackgroundProperty, "Brush381019");

            var rowStack = new StackPanel();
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
                Margin = new Thickness(0, 2, 0, 0)
            };
            typeText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

            rowStack.Children.Add(nameText);
            rowStack.Children.Add(typeText);
            row.Child = rowStack;

            var item = new ListBoxItem
            {
                Content = row,
                Tag = target,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            item.MouseLeftButtonUp += (_, _) =>
            {
                chosenChat = target;
                dialog.DialogResult = true;
                dialog.Close();
            };

            list.Items.Add(item);
        }

        panel.Children.Add(list);

        var cancelBtn = CreateDialogButton("Cancel", false);
        cancelBtn.HorizontalAlignment = HorizontalAlignment.Right;
        cancelBtn.Margin = new Thickness(0, 12, 0, 0);
        cancelBtn.Click += (_, _) => dialog.Close();
        panel.Children.Add(cancelBtn);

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
