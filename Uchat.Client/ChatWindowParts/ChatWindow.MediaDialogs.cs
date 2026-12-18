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

}
