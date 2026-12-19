using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService : IDisposable
{
    public static UchatClientService Instance { get; } = new();

    private TcpClient? _client;
    private NetworkStream? _stream;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private CancellationTokenSource? _readCts;
    private Task? _readLoopTask;
    private int _disposed;
    private string? _sessionToken;
    private TaskCompletionSource<UpdateMemberRoleResponseDto>? _updateMemberRoleTcs;
    private readonly object _privacyLock = new();
    private readonly List<BlockedUserDto> _blockedUsers = new();

    public event Action<ChatCreatedDto>? ChatCreated;
    public event Action<NewMessageDto>? NewMessage;
    public event Action<MessageEditedDto>? MessageEdited;
    public event Action<MessageDeletedDto>? MessageDeleted;
    public event Action<ChatReadUpdatedDto>? ChatReadUpdated;
    public event Action<MessagePinnedDto>? MessagePinned;
    public event Action<MessageReactionsUpdatedDto>? MessageReactionsUpdated;
    public event Action<CommentAddedDto>? CommentAdded;
    public event Action<GroupRenamedDto>? GroupRenamed;
    public event Action<ChatDeletedDto>? ChatDeleted;
    public event Action<GroupRoleUpdatedDto>? GroupRoleUpdated;
    public event Action<UserStatusChangedDto>? UserStatusChanged;
    public event Action<UserUsernameChangedDto>? UserUsernameChanged;
    public event Action<string>? ServerNotice;
    public event Action? ConnectionLost;
    public event Action? Reconnected;
    public event Action<MemberRoleUpdatedDto>? MemberRoleUpdated;
    public event Action<TypingStatusDto>? TypingStatusReceived;
    public event Action? PrivacyChanged;

    private static readonly string TokenFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lumio",
        "session.token");

    public string? Host { get; set; }
    public int Port { get; set; }

    public int? CurrentUserId { get; private set; }
    public string? CurrentUsername { get; private set; }
    public event Action<UserAvatarUpdatedDto>? UserAvatarUpdated;
    public event Action<UserProfileUpdatedDto>? UserProfileUpdated;
    public int CurrentAvatarVersion { get; private set; }
    public OnlineVisibility CurrentOnlineVisibility { get; private set; } = OnlineVisibility.Everyone;
    public bool CurrentAllowSearchByUsername { get; private set; } = true;


    private UchatClientService() { }

        private async Task EnsureConnectedAsync(CancellationToken cancellationToken = default)
        {
            if (_client is { Connected: true } && _stream is not null)
                return;

            if (string.IsNullOrWhiteSpace(Host) || Port <= 0)
                throw new InvalidOperationException("Server host or port is not configured.");

            CloseConnection();

            var client = new TcpClient();
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                await client.ConnectAsync(Host.Trim(), Port, cts.Token);

                _client = client;
                _stream = client.GetStream();
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

    private async Task<bool> SendAsync(Packet packet)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return false;

        bool lockAcquired = false;
        try
        {
            await _lock.WaitAsync();
            lockAcquired = true;

            if (_stream is null || Volatile.Read(ref _disposed) != 0)
                return false;

            await PacketTransport.SendPacketAsync(_stream, packet);
            return true;
        }
        catch
        {
            CloseConnection();
            return false;
        }
        finally
        {
            if (lockAcquired)
            {
                try { _lock.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

    private void StartReadLoop()
    {
        StopReadLoop();

        if (_stream is null || Volatile.Read(ref _disposed) != 0)
            return;

        var cts = new CancellationTokenSource();
        _readCts = cts;
        _readLoopTask = Task.Run(() => ReadLoopAsync(cts.Token));
    }

    private void StopReadLoop()
    {
        var cts = Interlocked.Exchange(ref _readCts, null);
        var task = Interlocked.Exchange(ref _readLoopTask, null);

        if (cts is null)
            return;

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        if (task is not null)
        {
            _ = task.ContinueWith(
                static (_, state) => ((CancellationTokenSource)state!).Dispose(),
                cts,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        else
        {
            cts.Dispose();
        }
    }

    private async Task SafeCloseConnectionAsync()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            CloseConnection();
            return;
        }

        bool lockAcquired = false;
        try
        {
            await _lock.WaitAsync();
            lockAcquired = true;
            CloseConnection();
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            if (lockAcquired)
            {
                try { _lock.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

        private async Task<bool> TryReconnectWithTokenAsync(CancellationToken token)
    {
        if (Volatile.Read(ref _disposed) != 0 || string.IsNullOrEmpty(_sessionToken))
        {
            return false;
        }

        try
        {
            await _lock.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        try
        {
            await EnsureConnectedAsync(token);

            var packet = Packet.Create(
                PacketType.TokenLoginRequest,
                new TokenLoginRequestDto(_sessionToken));

            await PacketTransport.SendPacketAsync(_stream!, packet, token);
            var response = await PacketTransport.ReceivePacketAsync(_stream!, token);

            if (response is null || response.Type != PacketType.AuthResponse)
            {
                CloseConnection();
                return false;
            }

            var dto = response.GetPayload<AuthResponseDto>();
            if (dto is not { Success: true })
            {
                CloseConnection();
                return false;
            }

            SetCurrentUser(dto, false);
            if (!string.IsNullOrEmpty(dto.Token))
                _sessionToken = dto.Token;

            return true;
        }
        catch
        {
            CloseConnection();
            return false;
        }
        finally
        {
            try
            {
                _lock.Release();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private TaskCompletionSource<CreateGroupResponseDto>? _createGroupTcs;
    private TaskCompletionSource<GetChatsResponseDto>? _getChatsTcs;
    private TaskCompletionSource<GetMessagesResponseDto>? _getMessagesTcs;
    private TaskCompletionSource<SendFileResponseDto>? _sendFileTcs;
    private TaskCompletionSource<DownloadFileResponseDto>? _downloadFileTcs;
    private readonly SemaphoreSlim _downloadFileGate = new(1, 1);
    private TaskCompletionSource<EditMessageResponseDto>? _editMessageTcs;
    private TaskCompletionSource<DeleteMessageResponseDto>? _deleteMessageTcs;
    private TaskCompletionSource<PinMessageResponseDto>? _pinMessageTcs;
    private TaskCompletionSource<ForwardMessageResponseDto>? _forwardMessageTcs;
    private TaskCompletionSource<ToggleReactionResponseDto>? _toggleReactionTcs;
    private TaskCompletionSource<SetChatPinResponseDto>? _setChatPinTcs;
    private TaskCompletionSource<SetChatMuteResponseDto>? _setChatMuteTcs;
    private TaskCompletionSource<RenameGroupResponseDto>? _renameGroupTcs;
    private TaskCompletionSource<DeleteChatResponseDto>? _deleteChatTcs;
    private TaskCompletionSource<LeaveGroupResponseDto>? _leaveGroupTcs;
    private TaskCompletionSource<RemoveGroupMemberResponseDto>? _removeGroupMemberTcs;
    private TaskCompletionSource<AddGroupMemberResponseDto>? _addGroupMemberTcs;
    private TaskCompletionSource<GetGroupMembersResponseDto>? _getGroupMembersTcs;
    private TaskCompletionSource<MarkChatReadResponseDto>? _markChatReadTcs;
    private TaskCompletionSource<UploadAvatarResponseDto>? _uploadAvatarTcs;
    private TaskCompletionSource<DeleteAvatarResponseDto>? _deleteAvatarTcs;
    private TaskCompletionSource<GetUserProfileResponseDto>? _getUserProfileTcs;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, TaskCompletionSource<GetAvatarResponseDto>> _getAvatarTcs = new();
    private TaskCompletionSource<GetPrivacySettingsResponseDto>? _getPrivacySettingsTcs;
    private TaskCompletionSource<UpdatePrivacySettingsResponseDto>? _updatePrivacySettingsTcs;
    private TaskCompletionSource<BlockUserResponseDto>? _blockUserTcs;
    private TaskCompletionSource<UnblockUserResponseDto>? _unblockUserTcs;

    public void CloseConnection()
    {
        _stream?.Dispose();
        _client?.Dispose();
        _stream = null;
        _client = null;
    }

    public void Disconnect()
    {
        StopReadLoop();
        CloseConnection();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        var task = _readLoopTask;
        Disconnect();

        if (task is not null)
        {
            _ = task.ContinueWith(
                static (_, state) => ((SemaphoreSlim)state!).Dispose(),
                _lock,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        else
        {
            _lock.Dispose();
        }
    }

}
