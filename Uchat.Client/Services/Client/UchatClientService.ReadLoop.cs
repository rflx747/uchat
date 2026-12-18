using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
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

}
