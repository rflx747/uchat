using System;
using System.Threading;
using System.Threading.Tasks;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    private TaskCompletionSource<SetStatusResponseDto>? _setStatusTcs;

    public UserStatus CurrentStatus { get; private set; } = UserStatus.Online;

    private bool TryHandleStatusPacket(Packet packet)
    {
        if (packet.Type != PacketType.SetStatusResponse)
            return false;

        if (packet.GetPayload<SetStatusResponseDto>() is { } res)
            Interlocked.Exchange(ref _setStatusTcs, null)?.TrySetResult(res);

        return true;
    }

    private void CancelPendingStatusRequests() =>
        Interlocked.Exchange(ref _setStatusTcs, null)?.TrySetCanceled();

    public async Task<SetStatusResponseDto> SetStatusAsync(UserStatus status)
    {
        var tcs = new TaskCompletionSource<SetStatusResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _setStatusTcs, tcs)?.TrySetCanceled();

        if (!await SendAsync(Packet.Create(PacketType.SetStatusRequest, new SetStatusRequestDto(status))))
        {
            Interlocked.Exchange(ref _setStatusTcs, null);
            return new SetStatusResponseDto(false, "Cannot connect to server.", CurrentStatus);
        }

        try
        {
            var res = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (res.Success)
                CurrentStatus = res.Status;

            return res;
        }
        catch
        {
            return new SetStatusResponseDto(false, "Server response timeout.", CurrentStatus);
        }
    }
}
