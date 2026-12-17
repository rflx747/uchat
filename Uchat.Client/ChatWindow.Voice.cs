using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LumioWpf.Services;

namespace LumioWpf;

public partial class ChatWindow
{
    private VoiceAudioService? _voiceAudio;
    private DispatcherTimer? _voiceTimer;
    private ChatMessageItem? _activeVoiceMessage;
    private bool _isSendingVoice;

    private VoiceAudioService EnsureVoiceService()
    {
        if (_voiceAudio != null)
            return _voiceAudio;

        _voiceAudio = new VoiceAudioService();
        _voiceAudio.PlaybackEnded += OnVoicePlaybackEnded;

        _voiceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _voiceTimer.Tick += OnVoiceTimerTick;

        return _voiceAudio;
    }

    protected override void OnClosed(EventArgs e)
    {
        DisposeVoiceResources();
        base.OnClosed(e);
    }

    private void DisposeVoiceResources()
    {
        if (_voiceTimer != null)
        {
            _voiceTimer.Stop();
            _voiceTimer.Tick -= OnVoiceTimerTick;
            _voiceTimer = null;
        }

        if (_voiceAudio != null)
        {
            _voiceAudio.PlaybackEnded -= OnVoicePlaybackEnded;
            _voiceAudio.Dispose();
            _voiceAudio = null;
        }

        _activeVoiceMessage = null;
    }

    private void StopVoiceIfPlayingMessage(int messageId)
    {
        if (messageId <= 0 || _voiceAudio == null)
            return;

        if (_voiceAudio.PlayingMessageId == messageId)
            _voiceAudio.StopPlayback();
    }

    private void ResetVoiceOnContextChange()
    {
        if (_voiceAudio == null)
            return;

        if (_voiceAudio.IsRecording)
        {
            _voiceAudio.CancelRecording();
            VoiceRecordingBar.Visibility = Visibility.Collapsed;
            VoiceRecordingTimeText.Text = "0:00";
        }

        if (_voiceAudio.PlayingMessageId > 0)
            _voiceAudio.StopPlayback();

        _voiceTimer?.Stop();
    }

    private void VoiceRecord_Click(object sender, RoutedEventArgs e)
    {
        if (selectedChat?.ChatId is not int)
        {
            ShowError("Select a chat first.");
            return;
        }

        var voice = EnsureVoiceService();
        if (voice.IsRecording)
        {
            _ = StopAndSendVoiceAsync();
            return;
        }

        try
        {
            voice.StartRecording();
            VoiceRecordingTimeText.Text = "0:00";
            VoiceRecordingBar.Visibility = Visibility.Visible;
            _voiceTimer?.Start();
        }
        catch (Exception ex)
        {
            ShowError($"Microphone error: {ex.Message}");
        }
    }

    private void VoiceCancel_Click(object sender, RoutedEventArgs e)
    {
        _voiceAudio?.CancelRecording();
        VoiceRecordingBar.Visibility = Visibility.Collapsed;
        VoiceRecordingTimeText.Text = "0:00";

        if (_voiceAudio == null || !_voiceAudio.IsPlaying)
            _voiceTimer?.Stop();
    }

    private async void VoiceSend_Click(object sender, RoutedEventArgs e)
    {
        await StopAndSendVoiceAsync();
    }

    private async Task StopAndSendVoiceAsync()
    {
        if (_isSendingVoice || _voiceAudio == null || !_voiceAudio.IsRecording)
            return;

        if (selectedChat?.ChatId is not int chatId)
        {
            _voiceAudio.CancelRecording();
            VoiceRecordingBar.Visibility = Visibility.Collapsed;
            return;
        }

        _isSendingVoice = true;
        try
        {
            var recorded = await _voiceAudio.StopRecordingAsync();
            VoiceRecordingBar.Visibility = Visibility.Collapsed;
            VoiceRecordingTimeText.Text = "0:00";

            if (_voiceAudio == null || !_voiceAudio.IsPlaying)
                _voiceTimer?.Stop();

            if (recorded == null)
                return;

            string tempPath = recorded.Value.FilePath;
            try
            {
                if (recorded.Value.Duration < TimeSpan.FromSeconds(1))
                    return;

                byte[] bytes = await File.ReadAllBytesAsync(tempPath);
                if (bytes.Length > 10 * 1024 * 1024)
                {
                    ShowError("Voice message exceeds the 10 MB limit.");
                    return;
                }

                string fileName = Path.GetFileName(tempPath);
                string base64 = Convert.ToBase64String(bytes);
                int? replyId = replyingToMessage?.MessageId;

                var res = await UchatClientService.Instance.SendFileAsync(chatId, fileName, base64, string.Empty, replyId, ActiveThreadRootMessageId);
                if (!res.Success)
                {
                    ShowError(res.Error ?? "Failed to send voice message.");
                    return;
                }

                CancelReply();
            }
            finally
            {
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch
                {
                }
            }
        }
        catch (Exception ex)
        {
            ShowError($"Failed to send voice message: {ex.Message}");
        }
        finally
        {
            _isSendingVoice = false;
        }
    }

    private async void VoicePlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (selectedChat?.ChatId is not int chatId ||
            sender is not FrameworkElement element ||
            element.DataContext is not ChatMessageItem message)
        {
            return;
        }

        e.Handled = true;
        await ToggleVoiceMessageAsync(chatId, message);
    }

    private async Task ToggleVoiceMessageAsync(int chatId, ChatMessageItem message)
    {
        if (!message.IsVoiceAttachment || message.MessageId <= 0)
            return;

        var voice = EnsureVoiceService();
        if (voice.IsRecording)
            return;

        if (_activeVoiceMessage != null && !ReferenceEquals(_activeVoiceMessage, message))
        {
            _activeVoiceMessage.IsVoicePlaying = false;
            _activeVoiceMessage.VoiceProgress = 0;
            _activeVoiceMessage.VoiceDurationText = _activeVoiceMessage.DefaultVoiceDurationText;
        }

        try
        {
            string localPath = GetCachedDownloadPath(message.MessageId, message.AttachmentName!);
            if (!File.Exists(localPath))
            {
                message.IsVoiceLoading = true;
                var res = await UchatClientService.Instance.DownloadFileAsync(chatId, message.MessageId);
                message.IsVoiceLoading = false;

                if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
                {
                    ShowError(res.Error ?? "Failed to download voice message.");
                    return;
                }

                string? dir = Path.GetDirectoryName(localPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                byte[] bytes = Convert.FromBase64String(res.Base64Data);
                await File.WriteAllBytesAsync(localPath, bytes);
            }

            bool isNowPlaying = voice.TogglePlayback(message.MessageId, localPath);
            _activeVoiceMessage = message;
            message.IsVoicePlaying = isNowPlaying;

            var total = voice.CurrentDuration;
            if (total > TimeSpan.Zero)
                message.VoiceDurationText = FormatVoiceTime(total);

            if (isNowPlaying)
                _voiceTimer?.Start();
            else if (!voice.IsRecording)
                _voiceTimer?.Stop();
        }
        catch (Exception ex)
        {
            message.IsVoiceLoading = false;
            message.IsVoicePlaying = false;
            ShowError($"Playback error: {ex.Message}");
        }
    }

    private void VoiceProgress_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement bar ||
            bar.DataContext is not ChatMessageItem message ||
            _voiceAudio == null ||
            _voiceAudio.PlayingMessageId != message.MessageId ||
            bar.ActualWidth <= 0)
        {
            return;
        }

        e.Handled = true;
        double ratio = Math.Clamp(e.GetPosition(bar).X / bar.ActualWidth, 0.0, 1.0);
        _voiceAudio.Seek(message.MessageId, ratio);
        message.VoiceProgress = ratio * 100.0;
        message.VoiceDurationText = FormatVoiceTime(_voiceAudio.CurrentPosition);
    }

    private void OnVoiceTimerTick(object? sender, EventArgs e)
    {
        if (_voiceAudio == null)
            return;

        if (_voiceAudio.IsRecording)
        {
            var elapsed = _voiceAudio.RecordingElapsed;
            VoiceRecordingTimeText.Text = FormatVoiceTime(elapsed);

            if (elapsed >= TimeSpan.FromMinutes(1))
                _ = StopAndSendVoiceAsync();
            return;
        }

        if (_voiceAudio.IsPlaying && _activeVoiceMessage != null)
        {
            var total = _voiceAudio.CurrentDuration;
            var pos = _voiceAudio.CurrentPosition;
            if (total > TimeSpan.Zero)
            {
                _activeVoiceMessage.VoiceProgress = Math.Clamp(pos.TotalSeconds / total.TotalSeconds * 100.0, 0.0, 100.0);
                _activeVoiceMessage.VoiceDurationText = $"{FormatVoiceTime(pos)} / {FormatVoiceTime(total)}";
            }
        }
    }

    private void OnVoicePlaybackEnded(int messageId)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_activeVoiceMessage != null && _activeVoiceMessage.MessageId == messageId)
            {
                _activeVoiceMessage.IsVoicePlaying = false;
                _activeVoiceMessage.VoiceProgress = 0;
                _activeVoiceMessage.VoiceDurationText = _activeVoiceMessage.DefaultVoiceDurationText;
                _activeVoiceMessage = null;
            }

            if (_voiceAudio == null || (!_voiceAudio.IsRecording && !_voiceAudio.IsPlaying))
                _voiceTimer?.Stop();
        });
    }

    private async Task ShowSharedVoiceDialogAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        await EnsureChatHistoryLoadedAsync(chat);

        var items = chat.Messages
            .Where(m => m.IsVoiceAttachment)
            .OrderByDescending(m => m.SentAt)
            .ToList();

        string subtitle = items.Count == 0
            ? chat.Name
            : $"{chat.Name} • {(items.Count == 1 ? "1 voice message" : $"{items.Count} voice messages")}";

        var dialog = CreateChatDialog("Voice", subtitle, out var panel);
        dialog.Width = 480;
        dialog.Height = 440;

        if (items.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "No voice messages yet.",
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
            var scroll = new ScrollViewer
            {
                MaxHeight = 270,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            var rowsPanel = new StackPanel();

            foreach (var item in items)
            {
                var row = new Border
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 8),
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1)
                };
                row.SetResourceReference(Border.BackgroundProperty, "Brush26060D");
                row.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var playCircle = new Border
                {
                    Width = 34,
                    Height = 34,
                    CornerRadius = new CornerRadius(17),
                    Margin = new Thickness(0, 0, 10, 0),
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center
                };
                playCircle.SetResourceReference(Border.BackgroundProperty, "Brush900D30");

                var playText = new TextBlock
                {
                    FontSize = 13,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                playText.SetBinding(TextBlock.TextProperty, new Binding(nameof(ChatMessageItem.VoicePlaySymbol))
                {
                    Source = item,
                    Mode = BindingMode.OneWay
                });
                playCircle.Child = playText;
                playCircle.MouseLeftButtonUp += async (_, e) =>
                {
                    e.Handled = true;
                    await ToggleVoiceMessageAsync(chatId, item);
                };
                Grid.SetColumn(playCircle, 0);
                grid.Children.Add(playCircle);

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

                var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var senderText = new TextBlock
                {
                    Text = item.Sender,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                senderText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

                var dateText = new TextBlock
                {
                    Text = item.SentAt.ToString("dd.MM.yyyy HH:mm"),
                    FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                dateText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
                DockPanel.SetDock(dateText, Dock.Right);
                header.Children.Add(dateText);
                header.Children.Add(senderText);
                info.Children.Add(header);

                var progressBar = new ProgressBar
                {
                    Minimum = 0,
                    Maximum = 100,
                    Height = 6,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };
                progressBar.SetResourceReference(ProgressBar.BackgroundProperty, "Brush381019");
                progressBar.SetResourceReference(ProgressBar.ForegroundProperty, "BrushF04B70");
                progressBar.SetBinding(ProgressBar.ValueProperty, new Binding(nameof(ChatMessageItem.VoiceProgress))
                {
                    Source = item,
                    Mode = BindingMode.OneWay
                });
                progressBar.MouseLeftButtonDown += (_, e) =>
                {
                    if (_voiceAudio == null ||
                        _voiceAudio.PlayingMessageId != item.MessageId ||
                        progressBar.ActualWidth <= 0)
                    {
                        return;
                    }

                    e.Handled = true;
                    double ratio = Math.Clamp(e.GetPosition(progressBar).X / progressBar.ActualWidth, 0.0, 1.0);
                    _voiceAudio.Seek(item.MessageId, ratio);
                    item.VoiceProgress = ratio * 100.0;
                    item.VoiceDurationText = FormatVoiceTime(_voiceAudio.CurrentPosition);
                };
                info.Children.Add(progressBar);

                var durationText = new TextBlock
                {
                    FontSize = 11,
                    Margin = new Thickness(0, 4, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                durationText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
                durationText.SetBinding(TextBlock.TextProperty, new Binding(nameof(ChatMessageItem.VoiceDurationText))
                {
                    Source = item,
                    Mode = BindingMode.OneWay
                });
                info.Children.Add(durationText);

                Grid.SetColumn(info, 1);
                grid.Children.Add(info);

                row.Child = grid;
                rowsPanel.Children.Add(row);
            }

            scroll.Content = rowsPanel;
            panel.Children.Add(scroll);
        }

        var closeBtn = new Button
        {
            Content = "Close",
            Width = 96,
            Height = 34,
            Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Cursor = Cursors.Hand
        };
        closeBtn.SetResourceReference(Button.BackgroundProperty, "Brush381019");
        closeBtn.SetResourceReference(Button.BorderBrushProperty, "Brush65303D");
        closeBtn.SetResourceReference(Button.ForegroundProperty, "BrushFFF5F6");
        closeBtn.Click += (_, _) => dialog.Close();
        panel.Children.Add(closeBtn);

        dialog.ShowDialog();
    }

    private static string FormatVoiceTime(TimeSpan time)
    {
        int totalMinutes = (int)time.TotalMinutes;
        return $"{totalMinutes}:{time.Seconds:D2}";
    }
}
