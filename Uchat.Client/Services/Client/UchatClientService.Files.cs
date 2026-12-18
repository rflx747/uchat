using System.Threading;
using System.Threading.Tasks;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    private TaskCompletionSource<GetFilesResponseDto>? _getFilesTcs;

    public async Task<GetFilesResponseDto> GetFilesAsync()
    {
        var tcs = new TaskCompletionSource<GetFilesResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getFilesTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetFilesRequest, new GetFilesRequestDto());
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getFilesTcs, null);
            return new GetFilesResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch
        {
            return new GetFilesResponseDto(false, "Server response timeout.");
        }
    }
}
