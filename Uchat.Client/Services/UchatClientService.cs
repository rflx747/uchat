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

    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5000;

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

            CloseConnection();

            var client = new TcpClient();
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                await client.ConnectAsync(Host, Port, cts.Token);

                _client = client;
                _stream = client.GetStream();
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

    private async Task<AuthResponseDto> SendAuthRequestAsync(Packet packet)
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureConnectedAsync();
            await PacketTransport.SendPacketAsync(_stream!, packet);
            var response = await PacketTransport.ReceivePacketAsync(_stream!);

            if (response is null || response.Type != PacketType.AuthResponse)
            {
                CloseConnection();
                return new AuthResponseDto(false, "Server closed the connection.");
            }

            var dto = response.GetPayload<AuthResponseDto>();
            return dto ?? new AuthResponseDto(false, "Invalid server response.");
        }
        catch (Exception)
        {
            CloseConnection();
            return new AuthResponseDto(false, "Cannot connect to server. Make sure Uchat.Server is running.");
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<AuthResponseDto> RegisterAsync(string username, string password)
    {
        var packet = Packet.Create(
            PacketType.RegisterRequest,
            new RegisterRequestDto(username, password));

        var res = await SendAuthRequestAsync(packet);
        if (res.Success)
        {
            _sessionToken = res.Token;
            SetCurrentUser(res);
        }

        return res;
    }

    public async Task<AuthResponseDto> LoginAsync(string username, string password, bool rememberMe)
    {
        var packet = Packet.Create(
            PacketType.LoginRequest,
            new LoginRequestDto(username, password, rememberMe));

        var res = await SendAuthRequestAsync(packet);
        if (res.Success)
        {
            _sessionToken = res.Token;
            if (rememberMe && !string.IsNullOrEmpty(res.Token))
                SaveToken(res.Token);
            else
                ClearToken();

            SetCurrentUser(res);
        }

        return res;
    }

    public async Task<AuthResponseDto?> TryAutoLoginAsync()
    {
        var token = LoadToken();
        if (string.IsNullOrEmpty(token))
            return null;

        var packet = Packet.Create(
            PacketType.TokenLoginRequest,
            new TokenLoginRequestDto(token));

        var res = await SendAuthRequestAsync(packet);
        if (res.Success)
        {
            _sessionToken = string.IsNullOrEmpty(res.Token) ? token : res.Token;
            SetCurrentUser(res);
        }
        else
            ClearToken();

        return res;
    }

    public async Task LogoutAsync()
    {
        StopReadLoop();
        ClearToken();
        _sessionToken = null;
        CurrentUserId = null;
        CurrentUsername = null;
        CurrentAvatarVersion = 0;
        CurrentProfile = null;
        CurrentOnlineVisibility = OnlineVisibility.Everyone;
        CurrentAllowSearchByUsername = true;
        lock (_privacyLock)
            _blockedUsers.Clear();

        await _lock.WaitAsync();
        try
        {
            if (_client is { Connected: true } && _stream is not null)
            {
                await PacketTransport.SendPacketAsync(
                    _stream,
                    Packet.Create(PacketType.LogoutRequest, new LogoutRequestDto()));
            }
        }
        catch
        {
        }
        finally
        {
            _lock.Release();
        }

        Disconnect();
    }

    private void SetCurrentUser(AuthResponseDto res, bool startReadLoop = true)
    {
        CurrentUserId = res.UserId;
        CurrentUsername = res.Username;
        CurrentAvatarVersion = res.AvatarVersion;
        CurrentStatus = res.Status;
        CurrentProfile = res.Profile;

        if (startReadLoop)
        {
            StartReadLoop();
        }
    }

    public Task<bool> CreateChatAsync(string username) =>
        SendAsync(Packet.Create(PacketType.CreateChatRequest, new CreateChatRequestDto(username)));

    public Task<bool> SendMessageAsync(int chatId, string text, int? replyToMessageId = null, int? threadRootMessageId = null) =>
        SendAsync(Packet.Create(PacketType.SendMessageRequest, new SendMessageRequestDto(chatId, text, replyToMessageId, threadRootMessageId)));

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

    private async Task ReadLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var stream = _stream;
            if (stream is not null)
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        var packet = await PacketTransport.ReceivePacketAsync(stream, token);
                        if (packet is null)
                            break;

                        switch (packet.Type)
                        {
                            case PacketType.ChatCreated:
                                if (packet.GetPayload<ChatCreatedDto>() is { } created)
                                    ChatCreated?.Invoke(created);
                                break;

                            case PacketType.NewMessage:
                                if (packet.GetPayload<NewMessageDto>() is { } message)
                                    NewMessage?.Invoke(message);
                                break;

                            case PacketType.EditMessageResponse:
                                if (packet.GetPayload<EditMessageResponseDto>() is { } editRes)
                                    Interlocked.Exchange(ref _editMessageTcs, null)?.TrySetResult(editRes);
                                break;

                            case PacketType.MessageEdited:
                                if (packet.GetPayload<MessageEditedDto>() is { } edited)
                                    MessageEdited?.Invoke(edited);
                                break;

                            case PacketType.DeleteMessageResponse:
                                if (packet.GetPayload<DeleteMessageResponseDto>() is { } delMsgRes)
                                    Interlocked.Exchange(ref _deleteMessageTcs, null)?.TrySetResult(delMsgRes);
                                break;

                            case PacketType.MessageDeleted:
                                if (packet.GetPayload<MessageDeletedDto>() is { } deletedMsg)
                                    MessageDeleted?.Invoke(deletedMsg);
                                break;

                            case PacketType.SystemNotice:
                                ServerNotice?.Invoke(packet.Content);
                                break;

                            case PacketType.CreateGroupResponse:
                                if (packet.GetPayload<CreateGroupResponseDto>() is { } groupRes)
                                    Interlocked.Exchange(ref _createGroupTcs, null)?.TrySetResult(groupRes);
                                break;

                            case PacketType.GetChatsResponse:
                                if (packet.GetPayload<GetChatsResponseDto>() is { } chatsRes)
                                    Interlocked.Exchange(ref _getChatsTcs, null)?.TrySetResult(chatsRes);
                                break;

                            case PacketType.GetMessagesResponse:
                                if (packet.GetPayload<GetMessagesResponseDto>() is { } msgRes)
                                    Interlocked.Exchange(ref _getMessagesTcs, null)?.TrySetResult(msgRes);
                                break;

                            case PacketType.AddGroupMemberResponse:
                                if (packet.GetPayload<AddGroupMemberResponseDto>() is { } addMemberRes)
                                    Interlocked.Exchange(ref _addGroupMemberTcs, null)?.TrySetResult(addMemberRes);
                                break;

                            case PacketType.GetGroupMembersResponse:
                                if (packet.GetPayload<GetGroupMembersResponseDto>() is { } membersRes)
                                    Interlocked.Exchange(ref _getGroupMembersTcs, null)?.TrySetResult(membersRes);
                                break;

                            case PacketType.SetChatPinResponse:
                                if (packet.GetPayload<SetChatPinResponseDto>() is { } pinRes)
                                    Interlocked.Exchange(ref _setChatPinTcs, null)?.TrySetResult(pinRes);
                                break;

                            case PacketType.SetChatMuteResponse:
                                if (packet.GetPayload<SetChatMuteResponseDto>() is { } muteRes)
                                    Interlocked.Exchange(ref _setChatMuteTcs, null)?.TrySetResult(muteRes);
                                break;

                            case PacketType.RenameGroupResponse:
                                if (packet.GetPayload<RenameGroupResponseDto>() is { } renameRes)
                                    Interlocked.Exchange(ref _renameGroupTcs, null)?.TrySetResult(renameRes);
                                break;

                            case PacketType.GroupRenamed:
                                if (packet.GetPayload<GroupRenamedDto>() is { } renamed)
                                    GroupRenamed?.Invoke(renamed);
                                break;

                            case PacketType.CreateEventResponse:
                                if (packet.GetPayload<CreateEventResponseDto>() is { } createEventRes)
                                    Interlocked.Exchange(ref _createEventTcs, null)?.TrySetResult(createEventRes);
                                break;

                            case PacketType.GetEventsResponse:
                                if (packet.GetPayload<GetEventsResponseDto>() is { } getEventsRes)
                                    Interlocked.Exchange(ref _getEventsTcs, null)?.TrySetResult(getEventsRes);
                                break;

                            case PacketType.DeleteEventResponse:
                                if (packet.GetPayload<DeleteEventResponseDto>() is { } deleteEventRes)
                                    Interlocked.Exchange(ref _deleteEventTcs, null)?.TrySetResult(deleteEventRes);
                                break;

                            case PacketType.GetMyGroupsResponse:
                                if (packet.GetPayload<GetMyGroupsResponseDto>() is { } myGroupsRes)
                                    Interlocked.Exchange(ref _getMyGroupsTcs, null)?.TrySetResult(myGroupsRes);
                                break;

                            case PacketType.DeleteChatResponse:
                                if (packet.GetPayload<DeleteChatResponseDto>() is { } delRes)
                                    Interlocked.Exchange(ref _deleteChatTcs, null)?.TrySetResult(delRes);
                                break;

                            case PacketType.ChatDeleted:
                                if (packet.GetPayload<ChatDeletedDto>() is { } deleted)
                                    ChatDeleted?.Invoke(deleted);
                                break;

                            case PacketType.LeaveGroupResponse:
                            {
                                var dto = packet.GetPayload<LeaveGroupResponseDto>();
                                if (dto is not null)
                                    Interlocked.Exchange(ref _leaveGroupTcs, null)?.TrySetResult(dto);
                                break;
                            }

                            case PacketType.RemoveGroupMemberResponse:
                            if (packet.GetPayload<RemoveGroupMemberResponseDto>() is { } removeRes)
                                Interlocked.Exchange(ref _removeGroupMemberTcs, null)?.TrySetResult(removeRes);
                            break;
                            
                            case PacketType.GroupRoleUpdated:
                            {
                                var dto = packet.GetPayload<GroupRoleUpdatedDto>();
                                if (dto is not null)
                                    GroupRoleUpdated?.Invoke(dto);
                                break;
                            }
                            case PacketType.SendFileResponse:
                                if (packet.GetPayload<SendFileResponseDto>() is { } sendFileRes)
                                    Interlocked.Exchange(ref _sendFileTcs, null)?.TrySetResult(sendFileRes);
                                break;

                            case PacketType.DownloadFileResponse:
                                if (packet.GetPayload<DownloadFileResponseDto>() is { } downloadFileRes)
                                    Interlocked.Exchange(ref _downloadFileTcs, null)?.TrySetResult(downloadFileRes);
                                break;

                            case PacketType.GetFilesResponse:
                                if (packet.GetPayload<GetFilesResponseDto>() is { } getFilesRes)
                                    Interlocked.Exchange(ref _getFilesTcs, null)?.TrySetResult(getFilesRes);
                                break;

                            case PacketType.ChatReadUpdated:
                                if (packet.GetPayload<ChatReadUpdatedDto>() is { } readUpdatedDto)
                                    ChatReadUpdated?.Invoke(readUpdatedDto);
                                break;

                            case PacketType.PinMessageResponse:
                                if (packet.GetPayload<PinMessageResponseDto>() is { } pinMsgRes)
                                    Interlocked.Exchange(ref _pinMessageTcs, null)?.TrySetResult(pinMsgRes);
                                break;

                            case PacketType.MessagePinned:
                                if (packet.GetPayload<MessagePinnedDto>() is { } msgPinnedDto)
                                    MessagePinned?.Invoke(msgPinnedDto);
                                break;

                            case PacketType.ForwardMessageResponse:
                                if (packet.GetPayload<ForwardMessageResponseDto>() is { } forwardRes)
                                    Interlocked.Exchange(ref _forwardMessageTcs, null)?.TrySetResult(forwardRes);
                                break;

                            case PacketType.ToggleReactionResponse:
                                if (packet.GetPayload<ToggleReactionResponseDto>() is { } toggleReactionRes)
                                    Interlocked.Exchange(ref _toggleReactionTcs, null)?.TrySetResult(toggleReactionRes);
                                break;

                            case PacketType.MessageReactionsUpdated:
                                if (packet.GetPayload<MessageReactionsUpdatedDto>() is { } reactionsUpdatedDto)
                                    MessageReactionsUpdated?.Invoke(reactionsUpdatedDto);
                                break;

                            case PacketType.GetCommentsResponse:
                                if (packet.GetPayload<GetCommentsResponseDto>() is { } getCommentsRes)
                                    Interlocked.Exchange(ref _getCommentsTcs, null)?.TrySetResult(getCommentsRes);
                                break;

                            case PacketType.AddCommentResponse:
                                if (packet.GetPayload<AddCommentResponseDto>() is { } addCommentRes)
                                    Interlocked.Exchange(ref _addCommentTcs, null)?.TrySetResult(addCommentRes);
                                break;

                            case PacketType.CommentAdded:
                                if (packet.GetPayload<CommentAddedDto>() is { } commentAddedDto)
                                    CommentAdded?.Invoke(commentAddedDto);
                                break;

                            case PacketType.SearchChannelsResponse:
                                if (packet.GetPayload<SearchChannelsResponseDto>() is { } searchChannelsRes)
                                    Interlocked.Exchange(ref _searchChannelsTcs, null)?.TrySetResult(searchChannelsRes);
                                break;

                            case PacketType.SubscribeChannelResponse:
                                if (packet.GetPayload<SubscribeChannelResponseDto>() is { } subChannelRes)
                                    Interlocked.Exchange(ref _subscribeChannelTcs, null)?.TrySetResult(subChannelRes);
                                break;

                            case PacketType.GetContactsResponse:
                                if (packet.GetPayload<GetContactsResponseDto>() is { } contactsRes)
                                    Interlocked.Exchange(ref _getContactsTcs, null)?.TrySetResult(contactsRes);
                                break;

                            case PacketType.AddContactResponse:
                                if (packet.GetPayload<AddContactResponseDto>() is { } addContactRes)
                                    Interlocked.Exchange(ref _addContactTcs, null)?.TrySetResult(addContactRes);
                                break;

                            case PacketType.RemoveContactResponse:
                                if (packet.GetPayload<RemoveContactResponseDto>() is { } removeContactRes)
                                    Interlocked.Exchange(ref _removeContactTcs, null)?.TrySetResult(removeContactRes);
                                break;

                            case PacketType.UserStatusChanged:
                                if (packet.GetPayload<UserStatusChangedDto>() is { } statusDto)
                                    UserStatusChanged?.Invoke(statusDto);
                                break;

                            case PacketType.UpdateUsernameResponse:
                                if (packet.GetPayload<UpdateUsernameResponseDto>() is { } updateUsernameRes)
                                {
                                    if (updateUsernameRes.Success && !string.IsNullOrWhiteSpace(updateUsernameRes.Username))
                                        CurrentUsername = updateUsernameRes.Username;

                                    Interlocked.Exchange(ref _updateUsernameTcs, null)?.TrySetResult(updateUsernameRes);
                                }
                                break;

                            case PacketType.UserUsernameChanged:
                                if (packet.GetPayload<UserUsernameChangedDto>() is { } usernameChangedDto)
                                {
                                    if (CurrentUserId == usernameChangedDto.UserId)
                                        CurrentUsername = usernameChangedDto.NewUsername;

                                    UserUsernameChanged?.Invoke(usernameChangedDto);
                                }
                                break;

                            case PacketType.MarkChatReadResponse:
                                if (packet.GetPayload<MarkChatReadResponseDto>() is { } markReadRes)
                                    Interlocked.Exchange(ref _markChatReadTcs, null)?.TrySetResult(markReadRes);
                                break;

                            case PacketType.UpdateMemberRoleResponse:
                            var res = packet.GetPayload<UpdateMemberRoleResponseDto>()
                                ?? new UpdateMemberRoleResponseDto(false, "Invalid response.");
                            Interlocked.Exchange(ref _updateMemberRoleTcs, null)?.TrySetResult(res);
                            break;

                            case PacketType.MemberRoleUpdated:
                                if (packet.GetPayload<MemberRoleUpdatedDto>() is { } roleDto)
                                MemberRoleUpdated?.Invoke(roleDto);
                                    break;
                            
                            case PacketType.TypingStatus:
                            if (packet.GetPayload<TypingStatusDto>() is { } typingDto)
                                TypingStatusReceived?.Invoke(typingDto);
                            break;

                            case PacketType.UploadAvatarResponse:
                                if (packet.GetPayload<UploadAvatarResponseDto>() is { } uploadAvatarRes)
                                {
                                    if (uploadAvatarRes.Success)
                                        CurrentAvatarVersion = uploadAvatarRes.AvatarVersion;
                                    Interlocked.Exchange(ref _uploadAvatarTcs, null)?.TrySetResult(uploadAvatarRes);
                                }
                                break;

                            case PacketType.DeleteAvatarResponse:
                                if (packet.GetPayload<DeleteAvatarResponseDto>() is { } deleteAvatarRes)
                                {
                                    if (deleteAvatarRes.Success)
                                        CurrentAvatarVersion = 0;
                                    Interlocked.Exchange(ref _deleteAvatarTcs, null)?.TrySetResult(deleteAvatarRes);
                                }
                                break;

                            case PacketType.GetAvatarResponse:
                                if (packet.GetPayload<GetAvatarResponseDto>() is { } getAvatarRes
                                    && _getAvatarTcs.TryRemove(getAvatarRes.UserId, out var avatarTcs))
                                {
                                    avatarTcs.TrySetResult(getAvatarRes);
                                }
                                break;

                            case PacketType.UserAvatarUpdated:
                                if (packet.GetPayload<UserAvatarUpdatedDto>() is { } avatarUpdatedDto)
                                {
                                    if (CurrentUserId == avatarUpdatedDto.UserId)
                                        CurrentAvatarVersion = avatarUpdatedDto.AvatarVersion;
                                    UserAvatarUpdated?.Invoke(avatarUpdatedDto);
                                }
                                break;

                            case PacketType.GetPrivacySettingsResponse:
                                if (packet.GetPayload<GetPrivacySettingsResponseDto>() is { } privacyRes)
                                {
                                    if (privacyRes.Success)
                                        ApplyPrivacySnapshot(privacyRes.OnlineVisibility, privacyRes.AllowSearchByUsername, privacyRes.BlockedUsers);
                                    Interlocked.Exchange(ref _getPrivacySettingsTcs, null)?.TrySetResult(privacyRes);
                                }
                                break;

                            case PacketType.UpdatePrivacySettingsResponse:
                                if (packet.GetPayload<UpdatePrivacySettingsResponseDto>() is { } updatePrivacyRes)
                                {
                                    if (updatePrivacyRes.Success)
                                        ApplyPrivacySettingsOnly(updatePrivacyRes.OnlineVisibility, updatePrivacyRes.AllowSearchByUsername);
                                    Interlocked.Exchange(ref _updatePrivacySettingsTcs, null)?.TrySetResult(updatePrivacyRes);
                                }
                                break;

                            case PacketType.BlockUserResponse:
                                if (packet.GetPayload<BlockUserResponseDto>() is { } blockRes)
                                {
                                    if (blockRes.Success && blockRes.BlockedUser is { } blockedUser)
                                        AddBlockedUserLocal(blockedUser);
                                    Interlocked.Exchange(ref _blockUserTcs, null)?.TrySetResult(blockRes);
                                }
                                break;

                            case PacketType.UnblockUserResponse:
                                if (packet.GetPayload<UnblockUserResponseDto>() is { } unblockRes)
                                {
                                    if (unblockRes.Success && unblockRes.TargetUserId > 0)
                                        RemoveBlockedUserLocal(unblockRes.TargetUserId);
                                    Interlocked.Exchange(ref _unblockUserTcs, null)?.TrySetResult(unblockRes);
                                }
                                break;


                            case PacketType.GetUserProfileResponse:
                                if (packet.GetPayload<GetUserProfileResponseDto>() is { } userProfileRes)
                                    Interlocked.Exchange(ref _getUserProfileTcs, null)?.TrySetResult(userProfileRes);
                                break;

                            case PacketType.UserProfileUpdated:
                                if (packet.GetPayload<UserProfileUpdatedDto>() is { } profileUpdatedDto)
                                    UserProfileUpdated?.Invoke(profileUpdatedDto);
                                break;
                                                
                            default:
                                if (!TryHandleStatusPacket(packet) && !TryHandleProfilePacket(packet))
                                    TryHandleTaskPacket(packet);
                                break;
                        }
                    }
                }
                catch
                {
                }
            }

            Interlocked.Exchange(ref _createGroupTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _getChatsTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _getMessagesTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _sendFileTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _downloadFileTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _editMessageTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _deleteMessageTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _addGroupMemberTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _removeGroupMemberTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _getGroupMembersTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _renameGroupTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _setChatPinTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _setChatMuteTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _deleteChatTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _createEventTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _getEventsTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _deleteEventTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _getMyGroupsTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _getContactsTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _addContactTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _removeContactTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _updateUsernameTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _markChatReadTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _updateMemberRoleTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _uploadAvatarTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _deleteAvatarTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _getPrivacySettingsTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _updatePrivacySettingsTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _blockUserTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _unblockUserTcs, null)?.TrySetCanceled();
            Interlocked.Exchange(ref _getUserProfileTcs, null)?.TrySetCanceled();

            foreach (var key in _getAvatarTcs.Keys)
            {
                if (_getAvatarTcs.TryRemove(key, out var pendingAvatarTcs))
                    pendingAvatarTcs.TrySetCanceled();
            }

            CancelPendingTaskRequests();
            CancelPendingStatusRequests();
            CancelPendingProfileRequests();

            if (token.IsCancellationRequested)
            {
                break;
            }

            ConnectionLost?.Invoke();
            await SafeCloseConnectionAsync();

            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(3000, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (await TryReconnectWithTokenAsync(token))
                {
                    Reconnected?.Invoke();
                    break;
                }
            }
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

    private static void SaveToken(string token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFilePath)!);
        File.WriteAllText(TokenFilePath, token);
    }

    private static string? LoadToken() =>
        File.Exists(TokenFilePath) ? File.ReadAllText(TokenFilePath).Trim() : null;

    public static void ClearToken()
    {
        if (File.Exists(TokenFilePath))
            File.Delete(TokenFilePath);
    }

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

    public Task SendTypingStatusAsync(int chatId, bool isTyping)
    {
        var packet = Packet.Create(
            PacketType.TypingStatus,
            new TypingStatusDto(chatId, 0, "", isTyping));
        return SendAsync(packet);
    }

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
