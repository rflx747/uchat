using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    public Task<bool> CreateChatAsync(string username) =>
        SendAsync(Packet.Create(PacketType.CreateChatRequest, new CreateChatRequestDto(username)));

    public async Task<GetChatsResponseDto> GetChatsAsync()
    {
        var tcs = new TaskCompletionSource<GetChatsResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getChatsTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetChatsRequest, new GetChatsRequestDto());

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getChatsTcs, null);
            return new GetChatsResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new GetChatsResponseDto(false, "Server response timeout.");
        }
    }

    private TaskCompletionSource<GetCommentsResponseDto>? _getCommentsTcs;
    private TaskCompletionSource<AddCommentResponseDto>? _addCommentTcs;
    private TaskCompletionSource<SearchChannelsResponseDto>? _searchChannelsTcs;
    private TaskCompletionSource<SubscribeChannelResponseDto>? _subscribeChannelTcs;

    public async Task<GetCommentsResponseDto> GetCommentsAsync(int chatId, int messageId)
    {
        var tcs = new TaskCompletionSource<GetCommentsResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getCommentsTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetCommentsRequest, new GetCommentsRequestDto(chatId, messageId));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getCommentsTcs, null);
            return new GetCommentsResponseDto(false, "Cannot connect to server.");
        }

        try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch { return new GetCommentsResponseDto(false, "Server response timeout."); }
    }

    public async Task<AddCommentResponseDto> AddCommentAsync(int chatId, int messageId, string text)
    {
        var tcs = new TaskCompletionSource<AddCommentResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _addCommentTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.AddCommentRequest, new AddCommentRequestDto(chatId, messageId, text));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _addCommentTcs, null);
            return new AddCommentResponseDto(false, "Cannot connect to server.");
        }

        try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch { return new AddCommentResponseDto(false, "Server response timeout."); }
    }

    public async Task<SearchChannelsResponseDto> SearchChannelsAsync(string? query = null)
    {
        var tcs = new TaskCompletionSource<SearchChannelsResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _searchChannelsTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.SearchChannelsRequest, new SearchChannelsRequestDto(query));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _searchChannelsTcs, null);
            return new SearchChannelsResponseDto(false, "Cannot connect to server.");
        }

        try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch { return new SearchChannelsResponseDto(false, "Server response timeout."); }
    }

    public async Task<SubscribeChannelResponseDto> SubscribeChannelAsync(int chatId)
    {
        var tcs = new TaskCompletionSource<SubscribeChannelResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _subscribeChannelTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.SubscribeChannelRequest, new SubscribeChannelRequestDto(chatId));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _subscribeChannelTcs, null);
            return new SubscribeChannelResponseDto(false, "Cannot connect to server.");
        }

        try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch { return new SubscribeChannelResponseDto(false, "Server response timeout."); }
    }

    public async Task<SetChatPinResponseDto> SetChatPinAsync(int chatId, bool isPinned)
    {
        var tcs = new TaskCompletionSource<SetChatPinResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _setChatPinTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.SetChatPinRequest,
            new SetChatPinRequestDto(chatId, isPinned));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _setChatPinTcs, null);
            return new SetChatPinResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new SetChatPinResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<SetChatMuteResponseDto> SetChatMuteAsync(int chatId, bool isMuted)
    {
        var tcs = new TaskCompletionSource<SetChatMuteResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _setChatMuteTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.SetChatMuteRequest,
            new SetChatMuteRequestDto(chatId, isMuted));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _setChatMuteTcs, null);
            return new SetChatMuteResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new SetChatMuteResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<DeleteChatResponseDto> DeleteChatAsync(int chatId)
    {
        var tcs = new TaskCompletionSource<DeleteChatResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _deleteChatTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.DeleteChatRequest,
            new DeleteChatRequestDto(chatId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _deleteChatTcs, null);
            return new DeleteChatResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new DeleteChatResponseDto(false, "Server response timeout.");
        }
    }

    public Task SendTypingStatusAsync(int chatId, bool isTyping)
    {
        var packet = Packet.Create(
            PacketType.TypingStatus,
            new TypingStatusDto(chatId, 0, "", isTyping));
        return SendAsync(packet);
    }

    public async Task<MarkChatReadResponseDto> MarkChatReadAsync(int chatId, int lastReadMessageId)
    {
        var tcs = new TaskCompletionSource<MarkChatReadResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _markChatReadTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.MarkChatReadRequest,
            new MarkChatReadRequestDto(chatId, lastReadMessageId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _markChatReadTcs, null);
            return new MarkChatReadResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new MarkChatReadResponseDto(false, "Server response timeout.");
        }
    }
}
