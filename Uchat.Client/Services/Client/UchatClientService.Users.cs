using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    private TaskCompletionSource<GetContactsResponseDto>? _getContactsTcs;
    private TaskCompletionSource<AddContactResponseDto>? _addContactTcs;
    private TaskCompletionSource<RemoveContactResponseDto>? _removeContactTcs;

    public async Task<GetContactsResponseDto> GetContactsAsync()
    {
        var tcs = new TaskCompletionSource<GetContactsResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getContactsTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetContactsRequest, new GetContactsRequestDto());
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getContactsTcs, null);
            return new GetContactsResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new GetContactsResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<AddContactResponseDto> AddContactAsync(string username)
    {
        var tcs = new TaskCompletionSource<AddContactResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _addContactTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.AddContactRequest, new AddContactRequestDto(username));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _addContactTcs, null);
            return new AddContactResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new AddContactResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<RemoveContactResponseDto> RemoveContactAsync(int contactUserId)
    {
        var tcs = new TaskCompletionSource<RemoveContactResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _removeContactTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.RemoveContactRequest, new RemoveContactRequestDto(contactUserId));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _removeContactTcs, null);
            return new RemoveContactResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new RemoveContactResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<UpdateUsernameResponseDto> UpdateUsernameAsync(string newUsername)
    {
        var tcs = new TaskCompletionSource<UpdateUsernameResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _updateUsernameTcs, tcs)?.TrySetCanceled();
    
        var packet = Packet.Create(PacketType.UpdateUsernameRequest, new UpdateUsernameRequestDto(newUsername));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _updateUsernameTcs, null);
            return new UpdateUsernameResponseDto(false, "Cannot connect to server.");
        }
    
        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new UpdateUsernameResponseDto(false, "Server response timeout.");
        }
    }
    
    private TaskCompletionSource<UpdateUsernameResponseDto>? _updateUsernameTcs;
    public async Task<UploadAvatarResponseDto> UploadAvatarAsync(string base64Data)
    {
        var tcs = new TaskCompletionSource<UploadAvatarResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _uploadAvatarTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.UploadAvatarRequest, new UploadAvatarRequestDto(base64Data));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _uploadAvatarTcs, null);
            return new UploadAvatarResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch
        {
            return new UploadAvatarResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<DeleteAvatarResponseDto> DeleteAvatarAsync()
    {
        var tcs = new TaskCompletionSource<DeleteAvatarResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _deleteAvatarTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.DeleteAvatarRequest, new DeleteAvatarRequestDto());
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _deleteAvatarTcs, null);
            return new DeleteAvatarResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new DeleteAvatarResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<GetAvatarResponseDto> GetAvatarAsync(int userId)
    {
        var tcs = new TaskCompletionSource<GetAvatarResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_getAvatarTcs.TryAdd(userId, tcs))
        {
            if (_getAvatarTcs.TryGetValue(userId, out var existing))
                return await existing.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }

        var packet = Packet.Create(PacketType.GetAvatarRequest, new GetAvatarRequestDto(userId));
        if (!await SendAsync(packet))
        {
            _getAvatarTcs.TryRemove(userId, out _);
            return new GetAvatarResponseDto(false, "Cannot connect to server.", userId);
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch
        {
            _getAvatarTcs.TryRemove(userId, out _);
            return new GetAvatarResponseDto(false, "Server response timeout.", userId);
        }
    }

    public IReadOnlyList<BlockedUserDto> GetBlockedUsersSnapshot()
    {
        lock (_privacyLock)
            return _blockedUsers.ToList();
    }

    public bool IsUserBlocked(string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
            return false;

        lock (_privacyLock)
            return _blockedUsers.Any(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
    }

    public bool IsUserBlocked(int userId)
    {
        if (userId <= 0)
            return false;

        lock (_privacyLock)
            return _blockedUsers.Any(u => u.UserId == userId);
    }

    private void ApplyPrivacySnapshot(
        OnlineVisibility visibility,
        bool allowSearch,
        List<BlockedUserDto>? blockedUsers)
    {
        CurrentOnlineVisibility = visibility;
        CurrentAllowSearchByUsername = allowSearch;
        lock (_privacyLock)
        {
            _blockedUsers.Clear();
            if (blockedUsers is not null)
                _blockedUsers.AddRange(blockedUsers);
        }
        PrivacyChanged?.Invoke();
    }

    private void ApplyPrivacySettingsOnly(OnlineVisibility visibility, bool allowSearch)
    {
        CurrentOnlineVisibility = visibility;
        CurrentAllowSearchByUsername = allowSearch;
        PrivacyChanged?.Invoke();
    }

    private void AddBlockedUserLocal(BlockedUserDto user)
    {
        lock (_privacyLock)
        {
            if (_blockedUsers.All(u => u.UserId != user.UserId))
                _blockedUsers.Add(user);
        }
        PrivacyChanged?.Invoke();
    }

    private void RemoveBlockedUserLocal(int userId)
    {
        lock (_privacyLock)
            _blockedUsers.RemoveAll(u => u.UserId == userId);
        PrivacyChanged?.Invoke();
    }

    public async Task<GetPrivacySettingsResponseDto> GetPrivacySettingsAsync()
    {
        var tcs = new TaskCompletionSource<GetPrivacySettingsResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getPrivacySettingsTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetPrivacySettingsRequest, new GetPrivacySettingsRequestDto());
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getPrivacySettingsTcs, null);
            return new GetPrivacySettingsResponseDto(false, "Cannot connect to server.");
        }

        try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch { return new GetPrivacySettingsResponseDto(false, "Server response timeout."); }
    }

    public async Task<UpdatePrivacySettingsResponseDto> UpdatePrivacySettingsAsync(
        OnlineVisibility visibility,
        bool allowSearchByUsername)
    {
        var tcs = new TaskCompletionSource<UpdatePrivacySettingsResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _updatePrivacySettingsTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.UpdatePrivacySettingsRequest,
            new UpdatePrivacySettingsRequestDto(visibility, allowSearchByUsername));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _updatePrivacySettingsTcs, null);
            return new UpdatePrivacySettingsResponseDto(false, "Cannot connect to server.");
        }

        try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch { return new UpdatePrivacySettingsResponseDto(false, "Server response timeout."); }
    }

    public async Task<BlockUserResponseDto> BlockUserAsync(int targetUserId = 0, string? username = null)
    {
        var tcs = new TaskCompletionSource<BlockUserResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _blockUserTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.BlockUserRequest,
            new BlockUserRequestDto(targetUserId, username));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _blockUserTcs, null);
            return new BlockUserResponseDto(false, "Cannot connect to server.");
        }

        try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch { return new BlockUserResponseDto(false, "Server response timeout."); }
    }

    public async Task<UnblockUserResponseDto> UnblockUserAsync(int targetUserId)
    {
        var tcs = new TaskCompletionSource<UnblockUserResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _unblockUserTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.UnblockUserRequest,
            new UnblockUserRequestDto(targetUserId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _unblockUserTcs, null);
            return new UnblockUserResponseDto(false, "Cannot connect to server.");
        }

        try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch { return new UnblockUserResponseDto(false, "Server response timeout."); }
    }

    public async Task<GetUserProfileResponseDto> GetUserProfileAsync(int userId)
    {
        var tcs = new TaskCompletionSource<GetUserProfileResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getUserProfileTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(
            PacketType.GetUserProfileRequest,
            new GetUserProfileRequestDto(userId));

        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getUserProfileTcs, null);
            return new GetUserProfileResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new GetUserProfileResponseDto(false, "Server response timeout.");
        }
    }
}
