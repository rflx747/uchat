using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Uchat.Shared;
using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Services;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Networking;

internal sealed partial class PacketRouter
{
    private async Task<bool> TryHandleUserPacketAsync(ClientSession session, Packet packet)
    {
        do
        {
            if (packet.Type == PacketType.UpdateProfileRequest)
            {
                var profileReq = packet.GetPayload<UpdateProfileRequestDto>();
                var profileRes = session.UserId is int profileUserId && profileReq?.Profile is { } profileData
                    ? await authService.UpdateProfileAsync(profileUserId, profileData)
                    : new UpdateProfileResponseDto(false, "Not authenticated.");

                await session.SendSafeAsync(Packet.Create(PacketType.UpdateProfileResponse, profileRes));

                if (profileRes.Success && profileRes.Profile is { } updatedProfile && session.UserId is int uid)
                {
                    var notice = Packet.Create(
                        PacketType.UserProfileUpdated,
                        new UserProfileUpdatedDto(uid, updatedProfile));

                    foreach (var s in sessions.Values)
                    {
                        if (s.UserId is not null)
                            await s.SendSafeAsync(notice);
                    }
                }
                continue;
            }

            if (packet.Type == PacketType.SetStatusRequest)
            {
                var statusReq = packet.GetPayload<SetStatusRequestDto>();
                if (session.UserId is not int statusUserId || statusReq is null)
                {
                    await session.SendSafeAsync(Packet.Create(
                        PacketType.SetStatusResponse,
                        new SetStatusResponseDto(false, "Not authenticated.")));
                    continue;
                }

                var statusRes = await authService.SetStatusAsync(statusUserId, statusReq.Status);
                if (statusRes.Success)
                {
                    UserPresence.Set(statusUserId, statusRes.Status);
                    await SyncUserVisibilityAsync(sessions, chatService, statusUserId, session.Username);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.SetStatusResponse, statusRes));
                continue;
            }

            if (packet.Type == PacketType.UploadAvatarRequest)
            {
                UploadAvatarResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new UploadAvatarResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<UploadAvatarRequestDto>();
                    res = req is null
                        ? new UploadAvatarResponseDto(false, "Invalid request payload.")
                        : await chatService.UploadAvatarAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.UploadAvatarResponse, res));

                if (res.Success && session.UserId is int uid)
                {
                    var notice = Packet.Create(PacketType.UserAvatarUpdated,
                        new UserAvatarUpdatedDto(uid, res.AvatarVersion));
                    foreach (var s in sessions.Values)
                    {
                        if (s.UserId is not null)
                            await s.SendSafeAsync(notice);
                    }
                }
                continue;
            }

            if (packet.Type == PacketType.DeleteAvatarRequest)
            {
                DeleteAvatarResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new DeleteAvatarResponseDto(false, "Not authorized.");
                }
                else
                {
                    res = await chatService.DeleteAvatarAsync(userId);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.DeleteAvatarResponse, res));

                if (res.Success && session.UserId is int uid)
                {
                    var notice = Packet.Create(PacketType.UserAvatarUpdated,
                        new UserAvatarUpdatedDto(uid, 0));
                    foreach (var s in sessions.Values)
                    {
                        if (s.UserId is not null)
                            await s.SendSafeAsync(notice);
                    }
                }
                continue;
            }

            if (packet.Type == PacketType.GetAvatarRequest)
            {
                GetAvatarResponseDto res;
                if (session.UserId is null)
                {
                    res = new GetAvatarResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<GetAvatarRequestDto>();
                    res = req is null
                        ? new GetAvatarResponseDto(false, "Invalid request payload.")
                        : await chatService.GetAvatarAsync(req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.GetAvatarResponse, res));
                continue;
            }

            if (packet.Type == PacketType.GetContactsRequest)
            {
                var res = session.UserId is not int userId
                    ? new GetContactsResponseDto(false, "Not authorized.")
                    : await chatService.GetContactsAsync(userId, GetOnlineUserIds(sessions));

                await session.SendSafeAsync(Packet.Create(PacketType.GetContactsResponse, res));
                continue;
            }

            if (packet.Type == PacketType.AddContactRequest)
            {
                AddContactResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new AddContactResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<AddContactRequestDto>();
                    res = req is null
                        ? new AddContactResponseDto(false, "Invalid request payload.")
                        : await chatService.AddContactAsync(userId, req, GetOnlineUserIds(sessions));
                }

                await session.SendSafeAsync(Packet.Create(PacketType.AddContactResponse, res));
                
                if (res.Success && session.UserId is int uid)
                    await SyncUserVisibilityAsync(sessions, chatService, uid, session.Username);

               continue;
            }

            if (packet.Type == PacketType.RemoveContactRequest)
            {
                RemoveContactResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new RemoveContactResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<RemoveContactRequestDto>();
                    res = req is null
                        ? new RemoveContactResponseDto(false, "Invalid request payload.")
                        : await chatService.RemoveContactAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.RemoveContactResponse, res));
             
                if (res.Success && session.UserId is int uid)
                    await SyncUserVisibilityAsync(sessions, chatService, uid, session.Username);
                
                continue;
            }

            if (packet.Type == PacketType.UpdateUsernameRequest)
            {
                UpdateUsernameResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new UpdateUsernameResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<UpdateUsernameRequestDto>();
                    if (req is null)
                    {
                        res = new UpdateUsernameResponseDto(false, "Invalid request payload.");
                    }
                    else
                    {
                        var updateRes = await chatService.UpdateUsernameAsync(userId, req);
                        res = updateRes.Response;

                        if (res.Success && !string.IsNullOrWhiteSpace(res.Username))
                        {
                            foreach (ClientSession s in sessions.Values)
                            {
                                if (s.UserId == userId)
                                    s.Username = res.Username;
                            }

                            if (updateRes.ChangedEvent is { } changedEvent)
                            {
                                await BroadcastUsernameChangedAsync(sessions, changedEvent);
                            }
                        }
                    }
                }

                await session.SendSafeAsync(Packet.Create(PacketType.UpdateUsernameResponse, res));
                continue;
            }

            if (packet.Type == PacketType.GetPrivacySettingsRequest)
            {
                var res = session.UserId is not int userId
                    ? new GetPrivacySettingsResponseDto(false, "Not authorized.")
                    : await chatService.GetPrivacySettingsAsync(userId);

                await session.SendSafeAsync(Packet.Create(PacketType.GetPrivacySettingsResponse, res));
                continue;
            }

            if (packet.Type == PacketType.UpdatePrivacySettingsRequest)
            {
                UpdatePrivacySettingsResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new UpdatePrivacySettingsResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<UpdatePrivacySettingsRequestDto>();
                    res = req is null
                        ? new UpdatePrivacySettingsResponseDto(false, "Invalid request payload.")
                        : await chatService.UpdatePrivacySettingsAsync(userId, req);

                    if (res.Success)
                        await SyncUserVisibilityAsync(sessions, chatService, userId, session.Username);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.UpdatePrivacySettingsResponse, res));
                continue;
            }

            if (packet.Type == PacketType.BlockUserRequest)
            {
                BlockUserResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new BlockUserResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<BlockUserRequestDto>();
                    res = req is null
                        ? new BlockUserResponseDto(false, "Invalid request payload.")
                        : await chatService.BlockUserAsync(userId, req);

                    if (res.Success && res.BlockedUser is { } blocked)
                    {
                        await SendToUsersAsync(sessions, [blocked.UserId],
                            Packet.Create(PacketType.UserStatusChanged,
                                new UserStatusChangedDto(userId, session.Username, false)));
                        await SendToUsersAsync(sessions, [userId],
                            Packet.Create(PacketType.UserStatusChanged,
                                new UserStatusChangedDto(blocked.UserId, blocked.Username, false)));
                    }
                }

                await session.SendSafeAsync(Packet.Create(PacketType.BlockUserResponse, res));
                continue;
            }

            if (packet.Type == PacketType.UnblockUserRequest)
            {
                UnblockUserResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new UnblockUserResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<UnblockUserRequestDto>();
                    if (req is null)
                    {
                        res = new UnblockUserResponseDto(false, "Invalid request payload.");
                    }
                    else
                    {
                        var (unblockRes, targetUsername) = await chatService.UnblockUserAsync(userId, req);
                        res = unblockRes;

                        if (res.Success && !string.IsNullOrEmpty(targetUsername))
                        {
                            var onlineIds = GetOnlineUserIds(sessions);
                            bool targetVisibleToMe = await chatService.CanViewerSeeTargetOnlineAsync(userId, req.TargetUserId, onlineIds);
                            await SendToUsersAsync(sessions, [userId],
                                Packet.Create(PacketType.UserStatusChanged,
                                    new UserStatusChangedDto(req.TargetUserId, targetUsername, targetVisibleToMe, UserPresence.Of(req.TargetUserId))));

                            bool meVisibleToTarget = await chatService.CanViewerSeeTargetOnlineAsync(req.TargetUserId, userId, onlineIds);
                            await SendToUsersAsync(sessions, [req.TargetUserId],
                                Packet.Create(PacketType.UserStatusChanged,
                                    new UserStatusChangedDto(userId, session.Username, meVisibleToTarget, UserPresence.Of(userId))));
                        }
                    }
                }

                await session.SendSafeAsync(Packet.Create(PacketType.UnblockUserResponse, res));
                continue;
            }

            if (packet.Type == PacketType.GetUserProfileRequest)
            {
                GetUserProfileResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new GetUserProfileResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<GetUserProfileRequestDto>();
                    res = req is null
                        ? new GetUserProfileResponseDto(false, "Invalid request payload.")
                        : await chatService.GetUserProfileAsync(userId, req, GetOnlineUserIds(sessions));
                }

                await session.SendSafeAsync(Packet.Create(PacketType.GetUserProfileResponse, res));
                continue;
            }

            return false;
        } while (false);

        return true;
    }
}
