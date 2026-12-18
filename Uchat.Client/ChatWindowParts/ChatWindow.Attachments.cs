using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumioWpf.Services;
using Uchat.Shared.Contracts;
using Wpf.Ui.Controls;

namespace LumioWpf;

public partial class ChatWindow
{
    private string? selectedAttachmentPath;

    private void ClearAttachment()
    {
        selectedAttachmentPath = null;
        if (AttachmentFileName != null)
            AttachmentFileName.Text = string.Empty;
        if (AttachmentFileSize != null)
            AttachmentFileSize.Text = string.Empty;
        if (AttachmentBanner != null)
            AttachmentBanner.Visibility = Visibility.Collapsed;
    }

    private void RemoveAttachment_Click(object sender, RoutedEventArgs e)
    {
        ClearAttachment();
        MessageInput.Focus();
    }

    private void AttachFile_Click(object sender, RoutedEventArgs e)
    {
        if (selectedChat?.ChatId is not int)
            return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Attach file",
            Filter = "All files (*.*)|*.*",
            Multiselect = false,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            var info = new System.IO.FileInfo(dialog.FileName);
            if (info.Length == 0)
            {
                ShowError("Selected file is empty.");
                return;
            }

            if (info.Length > 10 * 1024 * 1024)
            {
                ShowError("File size cannot exceed 10 MB.");
                return;
            }

            CancelEdit();
            selectedAttachmentPath = dialog.FileName;
            AttachmentFileName.Text = info.Name;
            AttachmentFileSize.Text = ChatMessageItem.FormatFileSize(info.Length);
            AttachmentBanner.Visibility = Visibility.Visible;
            MessageInput.Focus();
        }
    }

    private async void MessageAttachment_Click(object sender, MouseButtonEventArgs e)
    {
        if (selectedChat?.ChatId is int chatId &&
            sender is FrameworkElement element &&
            element.DataContext is ChatMessageItem message &&
            message.HasAttachment &&
            message.MessageId > 0)
        {
            e.Handled = true;
            await OpenAttachmentAsync(chatId, message.MessageId, message.AttachmentName!);
        }
    }

    private void InlineImageCard_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is ChatMessageItem message)
        {
            if (!LocalSettings.Current.AutoDownloadMedia && !message.HasInlineImage)
            {
                message.InlineImageFailed = true;
                message.IsImageLoading = false;
                return;
            }

            _ = EnsureInlineImageLoadedAsync(message);
        }
    }

    private void InlineImageCard_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is ChatMessageItem message)
        {
            if (!LocalSettings.Current.AutoDownloadMedia && !message.HasInlineImage)
            {
                message.InlineImageFailed = true;
                message.IsImageLoading = false;
                return;
            }

            _ = EnsureInlineImageLoadedAsync(message);
        }
    }

    private async Task OpenAttachmentAsync(int chatId, int messageId, string fileName)
    {
        if (IsImageFile(fileName))
        {
            await ShowImagePreviewAsync(chatId, messageId, fileName);
            return;
        }

        string cachedPath = GetCachedDownloadPath(messageId, fileName);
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

        var res = await UchatClientService.Instance.DownloadFileAsync(chatId, messageId);
        if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
        {
            ShowError(res.Error ?? "Failed to download file.");
            return;
        }

        try
        {
            byte[] bytes = Convert.FromBase64String(res.Base64Data);
            string downloadsDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Lumio",
                "Downloads");
            System.IO.Directory.CreateDirectory(downloadsDir);

            string safeName = System.IO.Path.GetFileName(res.FileName ?? fileName);
            string targetPath = System.IO.Path.Combine(downloadsDir, $"{messageId}_{safeName}");
            await System.IO.File.WriteAllBytesAsync(targetPath, bytes);

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = targetPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private async Task SaveAttachmentAsync(int chatId, int messageId, string fileName)
    {
        var res = await UchatClientService.Instance.DownloadFileAsync(chatId, messageId);
        if (!res.Success || string.IsNullOrEmpty(res.Base64Data))
        {
            ShowError(res.Error ?? "Failed to download file.");
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save file",
            FileName = res.FileName ?? fileName,
            Filter = "All files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            byte[] bytes = Convert.FromBase64String(res.Base64Data);
            await System.IO.File.WriteAllBytesAsync(dialog.FileName, bytes);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

}
