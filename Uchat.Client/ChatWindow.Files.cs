using LumioWpf.Services;
using System;
using System.Linq;
using System.Threading.Tasks;
using Uchat.Shared.Contracts;

namespace LumioWpf;

public partial class ChatWindow
{
    private static readonly System.Collections.Generic.HashSet<string> FilesTabVideoExt =
        new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v" };

    public async Task<System.Windows.Media.ImageSource?> LoadFilePreviewAsync(FileItemDto file)
    {
        if (!LocalSettings.Current.AutoDownloadMedia)
            return null;

        try
        {
            if (IsImageFile(file.FileName))
                return await LoadOrDownloadImageAsync(file.ChatId, file.MessageId);

            if (FilesTabVideoExt.Contains(System.IO.Path.GetExtension(file.FileName)))
                return await LoadOrDownloadVideoThumbnailAsync(file.ChatId, file.MessageId, file.FileName);
        }
        catch
        {
        }

        return null;
    }

    public Task OpenFileFromFilesTabAsync(FileItemDto file) =>
        OpenAttachmentAsync(file.ChatId, file.MessageId, file.FileName);

    public Task SaveFileFromFilesTabAsync(FileItemDto file) =>
        SaveAttachmentAsync(file.ChatId, file.MessageId, file.FileName);

    public async Task GoToMessageAsync(int chatId, int messageId)
    {
        var chat = chats.FirstOrDefault(c => c.ChatId == chatId);
        if (chat == null)
        {
            ShowCompactToast("Chat not found.");
            return;
        }

        ShowSection("Chats");

        isRefreshingChats = true;
        try
        {
            ChatList.SelectedItem = chat;
        }
        finally
        {
            isRefreshingChats = false;
        }

        await OpenChatAsync(chat);
        await Task.Delay(150);
        await ScrollToMessageAsync(messageId);
    }
}
