using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    public async Task<CreateGroupResponseDto> CreateGroupAsync(
        string title,
        bool isStudyGroup,
        bool isChannel = false,
        bool commentsEnabled = true,
        bool isPublic = true)
    {
        var tcs = new TaskCompletionSource<CreateGroupResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _createGroupTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.CreateGroupRequest,
            new CreateGroupRequestDto(title, isStudyGroup, isChannel, commentsEnabled, isPublic));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _createGroupTcs, null);
            return new CreateGroupResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new CreateGroupResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<AddGroupMemberResponseDto> AddGroupMemberAsync(int chatId, string username)
    {
        var tcs = new TaskCompletionSource<AddGroupMemberResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _addGroupMemberTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.AddGroupMemberRequest,
            new AddGroupMemberRequestDto(chatId, username));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _addGroupMemberTcs, null);
            return new AddGroupMemberResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new AddGroupMemberResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<GetGroupMembersResponseDto> GetGroupMembersAsync(int chatId)
    {
        var tcs = new TaskCompletionSource<GetGroupMembersResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getGroupMembersTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.GetGroupMembersRequest,
            new GetGroupMembersRequestDto(chatId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getGroupMembersTcs, null);
            return new GetGroupMembersResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new GetGroupMembersResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<RenameGroupResponseDto> RenameGroupAsync(int chatId, string newTitle)
    {
        var tcs = new TaskCompletionSource<RenameGroupResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _renameGroupTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.RenameGroupRequest,
            new RenameGroupRequestDto(chatId, newTitle));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _renameGroupTcs, null);
            return new RenameGroupResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new RenameGroupResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<LeaveGroupResponseDto> LeaveGroupAsync(int chatId)
    {
        var tcs = new TaskCompletionSource<LeaveGroupResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _leaveGroupTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.LeaveGroupRequest,
            new LeaveGroupRequestDto(chatId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _leaveGroupTcs, null);
            return new LeaveGroupResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new LeaveGroupResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<RemoveGroupMemberResponseDto> RemoveGroupMemberAsync(int chatId, int targetUserId)
    {
        var tcs = new TaskCompletionSource<RemoveGroupMemberResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _removeGroupMemberTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.RemoveGroupMemberRequest,
            new RemoveGroupMemberRequestDto(chatId, targetUserId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _removeGroupMemberTcs, null);
            return new RemoveGroupMemberResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new RemoveGroupMemberResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<UpdateMemberRoleResponseDto> UpdateMemberRoleAsync(int chatId, int targetUserId, string role)
    {
        var tcs = new TaskCompletionSource<UpdateMemberRoleResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _updateMemberRoleTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.UpdateMemberRoleRequest,
            new UpdateMemberRoleRequestDto(chatId, targetUserId, role));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _updateMemberRoleTcs, null);
            return new UpdateMemberRoleResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new UpdateMemberRoleResponseDto(false, "Server response timeout.");
        }
    }

}
