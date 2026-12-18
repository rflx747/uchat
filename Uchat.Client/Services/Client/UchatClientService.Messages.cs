using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    public Task<bool> SendMessageAsync(int chatId, string text, int? replyToMessageId = null, int? threadRootMessageId = null) =>
        SendAsync(Packet.Create(PacketType.SendMessageRequest, new SendMessageRequestDto(chatId, text, replyToMessageId, threadRootMessageId)));

    public async Task<GetMessagesResponseDto> GetMessagesAsync(int chatId, int? afterMessageId = null, int? threadRootMessageId = null)
    {
        var tcs = new TaskCompletionSource<GetMessagesResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getMessagesTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetMessagesRequest, new GetMessagesRequestDto(chatId, afterMessageId, threadRootMessageId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getMessagesTcs, null);
            return new GetMessagesResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new GetMessagesResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<EditMessageResponseDto> EditMessageAsync(int chatId, int messageId, string text)
    {
        var tcs = new TaskCompletionSource<EditMessageResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _editMessageTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.EditMessageRequest,
            new EditMessageRequestDto(chatId, messageId, text));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _editMessageTcs, null);
            return new EditMessageResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new EditMessageResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<DeleteMessageResponseDto> DeleteMessageAsync(int chatId, int messageId)
    {
        var tcs = new TaskCompletionSource<DeleteMessageResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _deleteMessageTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.DeleteMessageRequest,
            new DeleteMessageRequestDto(chatId, messageId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _deleteMessageTcs, null);
            return new DeleteMessageResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new DeleteMessageResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<SendFileResponseDto> SendFileAsync(
        int chatId,
        string fileName,
        string base64Data,
        string? caption,
        int? replyToMessageId = null,
        int? threadRootMessageId = null)
    {
        var tcs = new TaskCompletionSource<SendFileResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _sendFileTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.SendFileRequest,
            new SendFileRequestDto(chatId, fileName, base64Data, caption, replyToMessageId, threadRootMessageId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _sendFileTcs, null);
            return new SendFileResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        catch
        {
            return new SendFileResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<PinMessageResponseDto> PinMessageAsync(int chatId, int? messageId, bool isPinned = true)
    {
        var tcs = new TaskCompletionSource<PinMessageResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _pinMessageTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.PinMessageRequest,
            new PinMessageRequestDto(chatId, messageId, isPinned));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _pinMessageTcs, null);
            return new PinMessageResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new PinMessageResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<ForwardMessageResponseDto> ForwardMessageAsync(int sourceChatId, int messageId, int targetChatId)
    {
        var tcs = new TaskCompletionSource<ForwardMessageResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _forwardMessageTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.ForwardMessageRequest,
            new ForwardMessageRequestDto(sourceChatId, messageId, targetChatId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _forwardMessageTcs, null);
            return new ForwardMessageResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch
        {
            return new ForwardMessageResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<ToggleReactionResponseDto> ToggleReactionAsync(int chatId, int messageId, string emoji)
    {
        var tcs = new TaskCompletionSource<ToggleReactionResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _toggleReactionTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.ToggleReactionRequest,
            new ToggleReactionRequestDto(chatId, messageId, emoji));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _toggleReactionTcs, null);
            return new ToggleReactionResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new ToggleReactionResponseDto(false, "Server response timeout.");
        }
    }


    public async Task<DownloadFileResponseDto> DownloadFileAsync(int chatId, int messageId)
    {
        await _downloadFileGate.WaitAsync();
        try
        {
            var tcs = new TaskCompletionSource<DownloadFileResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _downloadFileTcs, tcs)?.TrySetCanceled();

            var packet = Packet.Create(
                PacketType.DownloadFileRequest,
                new DownloadFileRequestDto(chatId, messageId));

            if (!await SendAsync(packet))
            {
                Interlocked.CompareExchange(ref _downloadFileTcs, null, tcs);
                return new DownloadFileResponseDto(false, "Cannot connect to server.");
            }

            try
            {
                return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(15));
            }
            catch
            {
                Interlocked.CompareExchange(ref _downloadFileTcs, null, tcs);
                return new DownloadFileResponseDto(false, "Server response timeout.");
            }
        }
        finally
        {
            _downloadFileGate.Release();
        }
    }

}
