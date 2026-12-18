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
    private async Task<bool> TryHandleAuthPacketAsync(ClientSession session, Packet packet)
    {
        do
        {
            if (packet.Type == PacketType.RegisterRequest)
            {
                var req = packet.GetPayload<RegisterRequestDto>();
                var res = req is null
                    ? new AuthResponseDto(false, "Invalid request payload.")
                    : await authService.RegisterAsync(req);

                if (res.Success && res.UserId is int uid)
                {
                    UserPresence.Set(uid, res.Status);
                    bool wasOnline = IsUserOnline(sessions, uid);
                    session.UserId = uid;
                    session.Username = res.Username ?? string.Empty;
                    if (!wasOnline)
                    {
                        await BroadcastUserStatusAsync(sessions, chatService, uid, session.Username, true);
                    }
                }

                await session.SendSafeAsync(Packet.Create(PacketType.AuthResponse, res));
                continue;
            }

            if (packet.Type == PacketType.LoginRequest)
            {
                var req = packet.GetPayload<LoginRequestDto>();
                var res = req is null
                    ? new AuthResponseDto(false, "Invalid request payload.")
                    : await authService.LoginAsync(req);

                if (res.Success && res.UserId is int uid)
                {
                    UserPresence.Set(uid, res.Status);
                    bool wasOnline = IsUserOnline(sessions, uid);
                    session.UserId = uid;
                    session.Username = res.Username ?? string.Empty;
                    if (!wasOnline)
                    {
                        await BroadcastUserStatusAsync(sessions, chatService, uid, session.Username, true);
                    }
                }

                await session.SendSafeAsync(Packet.Create(PacketType.AuthResponse, res));
                continue;
            }

            if (packet.Type == PacketType.TokenLoginRequest)
            {
                var req = packet.GetPayload<TokenLoginRequestDto>();
                var res = req is null
                    ? new AuthResponseDto(false, "Invalid request payload.")
                    : await authService.LoginWithTokenAsync(req);

                if (res.Success && res.UserId is int uid)
                {
                    UserPresence.Set(uid, res.Status);
                    bool wasOnline = IsUserOnline(sessions, uid);
                    session.UserId = uid;
                    session.Username = res.Username ?? string.Empty;
                    if (!wasOnline)
                    {
                        await BroadcastUserStatusAsync(sessions, chatService, uid, session.Username, true);
                    }
                }

                await session.SendSafeAsync(Packet.Create(PacketType.AuthResponse, res));
                continue;
            }

            if (packet.Type == PacketType.LogoutRequest)
            {
                if (session.UserId is int uid)
                {
                    string uname = session.Username;
                    session.UserId = null;
                    session.Username = string.Empty;
                    if (!IsUserOnline(sessions, uid))
                    {
                        await BroadcastUserStatusAsync(sessions, chatService, uid, uname, false);
                    }
                }
                continue;
            }

            return false;
        } while (false);

        return true;
    }
}
