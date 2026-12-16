using System;
using System.Threading;
using System.Threading.Tasks;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    private TaskCompletionSource<UpdateProfileResponseDto>? _updateProfileTcs;

    public ProfileDto? CurrentProfile { get; private set; }

    private bool TryHandleProfilePacket(Packet packet)
    {
        if (packet.Type != PacketType.UpdateProfileResponse)
            return false;

        if (packet.GetPayload<UpdateProfileResponseDto>() is { } res)
            Interlocked.Exchange(ref _updateProfileTcs, null)?.TrySetResult(res);

        return true;
    }

    private void CancelPendingProfileRequests() =>
        Interlocked.Exchange(ref _updateProfileTcs, null)?.TrySetCanceled();

    public async Task<UpdateProfileResponseDto> UpdateProfileAsync(ProfileDto profile)
    {
        var tcs = new TaskCompletionSource<UpdateProfileResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _updateProfileTcs, tcs)?.TrySetCanceled();

        if (!await SendAsync(Packet.Create(PacketType.UpdateProfileRequest, new UpdateProfileRequestDto(profile))))
        {
            Interlocked.Exchange(ref _updateProfileTcs, null);
            return new UpdateProfileResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            var res = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (res.Success && res.Profile is { } saved)
                CurrentProfile = saved;

            return res;
        }
        catch
        {
            return new UpdateProfileResponseDto(false, "Server response timeout.");
        }
    }
}
