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
    private async Task<bool> TryHandleMessagePacketAsync(ClientSession session, Packet packet)
    {
        do
        {
            if (packet.Type == PacketType.GetMessagesRequest)
            {
                GetMessagesResponseDto res;
                if (session.UserId is null)
                {
                    res = new GetMessagesResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<GetMessagesRequestDto>();
                    res = req is null
                        ? new GetMessagesResponseDto(false, "Invalid request payload.")
                        : await chatService.GetChatMessagesAsync(session.UserId.Value, req.ChatId, req.AfterMessageId, req.ThreadRootMessageId);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.GetMessagesResponse, res));
                if (res.Success && res.ThreadRootMessageId is null && session.UserId is int readerId && res.Messages is { Count: > 0 })
                {
                    int maxId = res.Messages.Max(m => m.MessageId);
                    var otherIds = await chatService.GetOtherMemberIdsAsync(res.ChatId, readerId);
                    if (otherIds.Length > 0)
                    {
                        await SendToUsersAsync(sessions, otherIds,
                            Packet.Create(PacketType.ChatReadUpdated,
                                new ChatReadUpdatedDto(res.ChatId, readerId, maxId)));
                    }
                }
                continue;
            }

            if (packet.Type == PacketType.SendMessageRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(NotAuthenticated());
                    continue;
                }

                var req = packet.GetPayload<SendMessageRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Notice("Invalid request payload."));
                    continue;
                }

                var res = await chatService.SendMessageAsync(userId, session.Username, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Notice(res.Error!));
                    continue;
                }

                await SendToUsersAsync(sessions, res.Value!.MemberIds,
                    Packet.Create(PacketType.NewMessage, res.Value.Dto));
                continue;
            }

            if (packet.Type == PacketType.SendFileRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.SendFileResponse,
                        new SendFileResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<SendFileRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.SendFileResponse,
                        new SendFileResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.SendFileAsync(userId, session.Username, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.SendFileResponse,
                        new SendFileResponseDto(false, res.Error)));
                    continue;
                }

                await session.SendSafeAsync(Packet.Create(PacketType.SendFileResponse,
                    new SendFileResponseDto(true)));

                await SendToUsersAsync(sessions, res.Value!.MemberIds,
                    Packet.Create(PacketType.NewMessage, res.Value.Dto));
                continue;
            }

            if (packet.Type == PacketType.DownloadFileRequest)
            {
                DownloadFileResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new DownloadFileResponseDto(false, "Not authorized.");
                }
                else
                {
                    var req = packet.GetPayload<DownloadFileRequestDto>();
                    res = req is null
                        ? new DownloadFileResponseDto(false, "Invalid request payload.")
                        : await chatService.DownloadFileAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.DownloadFileResponse, res));
                continue;
            }

            if (packet.Type == PacketType.GetFilesRequest)
            {
                GetFilesResponseDto res;
                if (session.UserId is not int userId)
                {
                    res = new GetFilesResponseDto(false, "Not authorized.");
                }
                else
                {
                    res = await chatService.GetUserFilesAsync(userId);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.GetFilesResponse, res));
                continue;
            }

            if (packet.Type == PacketType.EditMessageRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.EditMessageResponse,
                        new EditMessageResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<EditMessageRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.EditMessageResponse,
                        new EditMessageResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.EditMessageAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.EditMessageResponse,
                        new EditMessageResponseDto(false, res.Error)));
                    continue;
                }

                await session.SendSafeAsync(Packet.Create(PacketType.EditMessageResponse,
                    new EditMessageResponseDto(
                        true,
                        null,
                        res.Value!.Dto.ChatId,
                        res.Value.Dto.MessageId,
                        res.Value.Dto.Text,
                        res.Value.Dto.EditedAtUtc)));

                await SendToUsersAsync(sessions, res.Value.MemberIds,
                    Packet.Create(PacketType.MessageEdited, res.Value.Dto));
                continue;
            }

            if (packet.Type == PacketType.DeleteMessageRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteMessageResponse,
                        new DeleteMessageResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<DeleteMessageRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteMessageResponse,
                        new DeleteMessageResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.DeleteMessageAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteMessageResponse,
                        new DeleteMessageResponseDto(false, res.Error)));
                    continue;
                }

                await session.SendSafeAsync(Packet.Create(PacketType.DeleteMessageResponse,
                    new DeleteMessageResponseDto(
                        true,
                        null,
                        res.Value!.Dto.ChatId,
                        res.Value.Dto.MessageId)));

                await SendToUsersAsync(sessions, res.Value.MemberIds,
                    Packet.Create(PacketType.MessageDeleted, res.Value.Dto));
                continue;
            }

            if (packet.Type == PacketType.PinMessageRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.PinMessageResponse,
                        new PinMessageResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<PinMessageRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.PinMessageResponse,
                        new PinMessageResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.PinMessageAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.PinMessageResponse,
                        new PinMessageResponseDto(false, res.Error)));
                    continue;
                }

                var dto = res.Value!.Dto;
                await session.SendSafeAsync(Packet.Create(PacketType.PinMessageResponse,
                    new PinMessageResponseDto(
                        true,
                        null,
                        dto.ChatId,
                        dto.PinnedMessageId,
                        dto.PinnedSender,
                        dto.PinnedPreview,
                        dto.PinnedMessages)));

                await SendToUsersAsync(sessions, res.Value.MemberIds,
                    Packet.Create(PacketType.MessagePinned, dto));
                continue;
            }

            if (packet.Type == PacketType.ForwardMessageRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.ForwardMessageResponse,
                        new ForwardMessageResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<ForwardMessageRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.ForwardMessageResponse,
                        new ForwardMessageResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.ForwardMessageAsync(userId, session.Username, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.ForwardMessageResponse,
                        new ForwardMessageResponseDto(false, res.Error)));
                    continue;
                }

                await session.SendSafeAsync(Packet.Create(PacketType.ForwardMessageResponse,
                    new ForwardMessageResponseDto(true)));

                await SendToUsersAsync(sessions, res.Value!.MemberIds,
                    Packet.Create(PacketType.NewMessage, res.Value.Dto));
                continue;
            }

            if (packet.Type == PacketType.ToggleReactionRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.ToggleReactionResponse,
                        new ToggleReactionResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<ToggleReactionRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.ToggleReactionResponse,
                        new ToggleReactionResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.ToggleReactionAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.ToggleReactionResponse,
                        new ToggleReactionResponseDto(false, res.Error)));
                    continue;
                }

                var dto = res.Value!.Dto;
                await session.SendSafeAsync(Packet.Create(PacketType.ToggleReactionResponse,
                    new ToggleReactionResponseDto(true, null, dto.ChatId, dto.MessageId, dto.Reactions)));

                await SendToUsersAsync(sessions, res.Value.MemberIds,
                    Packet.Create(PacketType.MessageReactionsUpdated, dto));
                continue;
            }

            if (packet.Type == PacketType.GetCommentsRequest)
            {
                GetCommentsResponseDto res;
                if (session.UserId is not int userId)
                    res = new GetCommentsResponseDto(false, "Not authorized.");
                else
                {
                    var req = packet.GetPayload<GetCommentsRequestDto>();
                    res = req is null
                        ? new GetCommentsResponseDto(false, "Invalid request payload.")
                        : await chatService.GetCommentsAsync(userId, req);
                }

                await session.SendSafeAsync(Packet.Create(PacketType.GetCommentsResponse, res));
                continue;
            }

            if (packet.Type == PacketType.AddCommentRequest)
            {
                if (session.UserId is not int userId)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.AddCommentResponse,
                        new AddCommentResponseDto(false, "Not authorized.")));
                    continue;
                }

                var req = packet.GetPayload<AddCommentRequestDto>();
                if (req is null)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.AddCommentResponse,
                        new AddCommentResponseDto(false, "Invalid request payload.")));
                    continue;
                }

                var res = await chatService.AddCommentAsync(userId, req);
                if (!res.Success)
                {
                    await session.SendSafeAsync(Packet.Create(PacketType.AddCommentResponse,
                        new AddCommentResponseDto(false, res.Error)));
                    continue;
                }

                var dto = res.Value!.Dto;
                await session.SendSafeAsync(Packet.Create(PacketType.AddCommentResponse,
                    new AddCommentResponseDto(true, null, dto.Comment, dto.CommentCount)));

                await SendToUsersAsync(sessions, res.Value.MemberIds,
                    Packet.Create(PacketType.CommentAdded, dto));
                continue;
            }

            return false;
        } while (false);

        return true;
    }
}
