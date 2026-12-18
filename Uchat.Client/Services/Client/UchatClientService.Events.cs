using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    // ---- Календарь ----
    private TaskCompletionSource<CreateEventResponseDto>? _createEventTcs;
    private TaskCompletionSource<GetEventsResponseDto>? _getEventsTcs;
    private TaskCompletionSource<DeleteEventResponseDto>? _deleteEventTcs;
    private TaskCompletionSource<GetMyGroupsResponseDto>? _getMyGroupsTcs;

    public async Task<CreateEventResponseDto> CreateEventAsync(string title, string? description, DateTime startUtc, DateTime endUtc, int? chatId = null)
    {
        var tcs = new TaskCompletionSource<CreateEventResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _createEventTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.CreateEventRequest, new CreateEventRequestDto(title, description, startUtc, endUtc, chatId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _createEventTcs, null);
            return new CreateEventResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new CreateEventResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<GetEventsResponseDto> GetEventsAsync(DateTime fromUtc, DateTime toUtc)
    {
        var tcs = new TaskCompletionSource<GetEventsResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getEventsTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetEventsRequest, new GetEventsRequestDto(fromUtc, toUtc));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getEventsTcs, null);
            return new GetEventsResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new GetEventsResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<DeleteEventResponseDto> DeleteEventAsync(int id)
    {
        var tcs = new TaskCompletionSource<DeleteEventResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _deleteEventTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.DeleteEventRequest, new DeleteEventRequestDto(id));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _deleteEventTcs, null);
            return new DeleteEventResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new DeleteEventResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<GetMyGroupsResponseDto> GetMyGroupsAsync()
    {
        var tcs = new TaskCompletionSource<GetMyGroupsResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getMyGroupsTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetMyGroupsRequest, new GetMyGroupsRequestDto());

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getMyGroupsTcs, null);
            return new GetMyGroupsResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new GetMyGroupsResponseDto(false, "Server response timeout.");
        }
    }

}
