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
    private async Task<bool> TryHandleChatPacketAsync(ClientSession session, Packet packet)
    {
        do
        {
            if (packet.Type == PacketType.GetChatsRequest)
            {
                var res = session.UserId is null
                    ? new GetChatsResponseDto(false, "Not authorized.")
                    : await chatService.GetUserChatsAsync(session.UserId.Value, GetOnlineUserIds(sessions));

                await session.SendSafeAsync(Packet.Create(PacketType.GetChatsResponse, res));
                continue;
            }

            if (packet.Type == PacketType.MarkChatReadRequest)
            {
                MarkChatReadResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new MarkChatReadResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<MarkChatReadRequestDto>();
                    res = req is null
                        ? new MarkChatReadResponseDto(false, "Invalid request payload.")
                        : await chatService.MarkChatReadAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.MarkChatReadResponse, res));
                if (res.Success && session.UserId is int readerId && res.LastReadMessageId > 0)
                {
                    var otherIds = await chatService.GetOtherMemberIdsAsync(res.ChatId, readerId);
                    if (otherIds.Length > 0)
                    {
                        await SendToUsersAsync(sessions, otherIds,
                            Packet.Create(PacketType.ChatReadUpdated,
                                new ChatReadUpdatedDto(res.ChatId, readerId, res.LastReadMessageId)));
                    }
                }
                continue;
            }

            if (packet.Type == PacketType.CreateChatRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(NotAuthenticated());
                    continue;
                }

                var req = packet.GetPayload<CreateChatRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Notice("Invalid request payload."));
                    continue;
                }

                var res = await chatService.CreateChatAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Notice(res.Error!));
                    continue;
                }

                var onlineIds = GetOnlineUserIds(sessions);
                foreach (var memberId in res.Value!.MemberIds)
                {
                    int otherId = memberId == userId ? res.Value.Dto.OtherUserId!.Value : userId;
                    var title = memberId == userId ? res.Value.Dto.Title : session.Username;
                    bool isOtherOnline = await chatService.CanViewerSeeTargetOnlineAsync(memberId, otherId, onlineIds);
                    await SendToUsersAsync(sessions, [memberId],
                        Packet.Create(PacketType.ChatCreated,
                            new ChatCreatedDto(
                                res.Value.Dto.ChatId,
                                title,
                                OtherUserId: otherId,
                                IsOnline: isOtherOnline,
                                Status: UserPresence.Of(otherId))));
                }
                continue;
            }

            if (packet.Type == PacketType.SearchChannelsRequest)
            {
                SearchChannelsResponseDto res;
                if (session.UserId is not int userId)
                    res = new SearchChannelsResponseDto(false, "Not authorized.");
                else
                {
                    var req = packet.GetPayload<SearchChannelsRequestDto>() ?? new SearchChannelsRequestDto();
                    res = await chatService.SearchPublicChannelsAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.SearchChannelsResponse, res));
                continue;
            }

            if (packet.Type == PacketType.SubscribeChannelRequest)
            {
                SubscribeChannelResponseDto res;
                if (session.UserId is not int userId)
                    res = new SubscribeChannelResponseDto(false, "Not authorized.");
                else
                {
                    var req = packet.GetPayload<SubscribeChannelRequestDto>();
                    res = req is null
                        ? new SubscribeChannelResponseDto(false, "Invalid request payload.")
                        : await chatService.SubscribeChannelAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.SubscribeChannelResponse, res));
                continue;
            }

            if (packet.Type == PacketType.SetChatPinRequest)
            {
                SetChatPinResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new SetChatPinResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<SetChatPinRequestDto>();
                    res = req is null
                        ? new SetChatPinResponseDto(false, "Invalid request payload.")
                        : await chatService.SetChatPinAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.SetChatPinResponse, res));
                continue;
            }

            if (packet.Type == PacketType.SetChatMuteRequest)
            {
                SetChatMuteResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new SetChatMuteResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<SetChatMuteRequestDto>();
                    res = req is null
                        ? new SetChatMuteResponseDto(false, "Invalid request payload.")
                        : await chatService.SetChatMuteAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.SetChatMuteResponse, res));
                continue;
            }

            if (packet.Type == PacketType.DeleteChatRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteChatResponse,
                        new DeleteChatResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<DeleteChatRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteChatResponse,
                        new DeleteChatResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.DeleteChatAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteChatResponse,
                        new DeleteChatResponseDto(false, res.Error)));
                    continue;
                }

                await session.SendSafeAsync(Packet.Create(PacketType.DeleteChatResponse,
                    new DeleteChatResponseDto(true, null, res.Value!.Dto.ChatId)));

                await SendToUsersAsync(sessions, res.Value.MemberIds,
                    Packet.Create(PacketType.ChatDeleted, res.Value.Dto));
                continue;
            }

            if (packet.Type == PacketType.TypingStatus)
            {
                if (session.UserId is not int userId)
                    continue;

                var req = packet.GetPayload<TypingStatusDto>();
                if (req is null || req.ChatId <= 0)
                    continue;

                var targets = await chatService.GetTypingTargetsAsync(req.ChatId, userId);
                if (targets is null || targets.Value.RecipientIds.Length == 0)
                    continue;

                var push = Packet.Create(
                    PacketType.TypingStatus,
                    new TypingStatusDto(req.ChatId, userId, targets.Value.Username, req.IsTyping));

                await SendToUsersAsync(sessions, targets.Value.RecipientIds, push);
                continue;
            }

            return false;
        } while (false);

        return true;
    }
}
