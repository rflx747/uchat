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
    private async Task<bool> TryHandleGroupPacketAsync(ClientSession session, Packet packet)
    {
        do
        {
            if (packet.Type == PacketType.CreateGroupRequest)
            {
                CreateGroupResponseDto res;
                if (session.UserId is null)
                {
                    res = new CreateGroupResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<CreateGroupRequestDto>();
                    res = req is null
                        ? new CreateGroupResponseDto(false, "Invalid request payload.")
                        : await chatService.CreateGroupAsync(session.UserId.Value, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.CreateGroupResponse, res));
                continue;
            }

            if (packet.Type == PacketType.AddGroupMemberRequest)
            {
                AddGroupMemberResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new AddGroupMemberResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<AddGroupMemberRequestDto>();
                    if (req is null)
                    {
                        res = new AddGroupMemberResponseDto(false, "Invalid request payload.");
                    }
                    else
                    {
                        var addRes = await chatService.AddGroupMemberAsync(userId, req, GetOnlineUserIds(sessions));
                        res = addRes.Response;

                        if (res.Success && addRes.AddedUserId is int addedId)
                        {
                            await SendToUsersAsync(sessions, [addedId],
                                Packet.Create(PacketType.ChatCreated,
                                    new ChatCreatedDto(req.ChatId, addRes.ChatTitle, true, addRes.IsStudyGroup, IsChannel: addRes.IsChannel)));
                        }
                    }
                }

                await session.SendSafeAsync(Packet.Create(PacketType.AddGroupMemberResponse, res));
                continue;
            }

            if (packet.Type == PacketType.GetGroupMembersRequest)
            {
                GetGroupMembersResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new GetGroupMembersResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<GetGroupMembersRequestDto>();
                    res = req is null
                        ? new GetGroupMembersResponseDto(false, "Invalid request payload.")
                        : await chatService.GetGroupMembersAsync(userId, req.ChatId, GetOnlineUserIds(sessions));
                }

                await session.SendSafeAsync(Packet.Create(PacketType.GetGroupMembersResponse, res));
                continue;
            }

            if (packet.Type == PacketType.RenameGroupRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.RenameGroupResponse,
                        new RenameGroupResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<RenameGroupRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.RenameGroupResponse,
                        new RenameGroupResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.RenameGroupAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.RenameGroupResponse,
                        new RenameGroupResponseDto(false, res.Error)));
                    continue;
                }

                await session.SendSafeAsync(Packet.Create(PacketType.RenameGroupResponse,
                    new RenameGroupResponseDto(true, null, res.Value!.Dto.ChatId, res.Value.Dto.Title)));

                await SendToUsersAsync(sessions, res.Value.MemberIds,
                    Packet.Create(PacketType.GroupRenamed, res.Value.Dto));
                continue;
            }

            if (packet.Type == PacketType.LeaveGroupRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.LeaveGroupResponse,
                        new LeaveGroupResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<LeaveGroupRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.LeaveGroupResponse,
                        new LeaveGroupResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.LeaveGroupAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.LeaveGroupResponse,
                        new LeaveGroupResponseDto(false, res.Error)));
                    continue;
                }

                await session.SendSafeAsync(Packet.Create(PacketType.LeaveGroupResponse,
                    new LeaveGroupResponseDto(true, null, res.Value!.ChatId)));

                if (res.Value.NewAdminUserId is int newAdminId)
                {
                    await SendToUsersAsync(sessions, new[] { newAdminId },
                        Packet.Create(PacketType.GroupRoleUpdated,
                            new GroupRoleUpdatedDto(res.Value.ChatId, "Admin")));
                }

                continue;
            }

            if (packet.Type == PacketType.RemoveGroupMemberRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.RemoveGroupMemberResponse,
                        new RemoveGroupMemberResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<RemoveGroupMemberRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.RemoveGroupMemberResponse,
                        new RemoveGroupMemberResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.RemoveGroupMemberAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.RemoveGroupMemberResponse,
                        new RemoveGroupMemberResponseDto(false, res.Error)));
                    continue;
                }

                await session.SendSafeAsync(Packet.Create(PacketType.RemoveGroupMemberResponse,
                    new RemoveGroupMemberResponseDto(true, null, res.Value!.ChatId, res.Value.RemovedUserId)));

                await SendToUsersAsync(sessions, new[] { res.Value.RemovedUserId },
                    Packet.Create(PacketType.ChatDeleted, new ChatDeletedDto(res.Value.ChatId)));

                continue;
            }

            if (packet.Type == PacketType.UpdateMemberRoleRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(
                        PacketType.UpdateMemberRoleResponse,
                        new UpdateMemberRoleResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<UpdateMemberRoleRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(
                        PacketType.UpdateMemberRoleResponse,
                        new UpdateMemberRoleResponseDto(false, "Invalid request.")));
                    continue;
                }

                var result = await chatService.UpdateMemberRoleAsync(userId, req);
                if (!result.Success)
                {
                    await session.SendSafeAsync(Packet.Create(
                        PacketType.UpdateMemberRoleResponse,
                        new UpdateMemberRoleResponseDto(false, result.Error)));
                    continue;
                }

                var data = result.Value!; // если в ChatResult свойство называется Data — замени на result.Data!
                var dto = data.Dto;

                await session.SendSafeAsync(Packet.Create(
                    PacketType.UpdateMemberRoleResponse,
                    new UpdateMemberRoleResponseDto(true, null, dto.ChatId, dto.TargetUserId, dto.Role)));

                var push = Packet.Create(PacketType.MemberRoleUpdated, dto);
                await SendToUsersAsync(sessions, data.MemberIds, push);
                continue;
            }

            return false;
        } while (false);

        return true;
    }
}
