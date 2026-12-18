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

internal sealed partial class PacketRouter(
    ConcurrentDictionary<Guid, ClientSession> sessions,
    AuthService authService,
    ChatService chatService,
    EventService eventService,
    TaskService taskService)
{
    public async Task HandleClientAsync(TcpClient tcpClient, CancellationToken shutdownToken)
    {
        var sessionId = Guid.NewGuid();
        using (tcpClient)
        await using (NetworkStream stream = tcpClient.GetStream())
        using (var session = new ClientSession(sessionId, stream))
        {
            sessions[sessionId] = session;
    
            try
            {
                while (true)
                {
                    Packet? packet = await PacketTransport.ReceivePacketAsync(stream, shutdownToken);
                    if (packet == null)
                    {
                        break;
                    }
    

                    if (await TryHandleAuthPacketAsync(session, packet))
                        continue;
                    if (await TryHandleChatPacketAsync(session, packet))
                        continue;
                    if (await TryHandleMessagePacketAsync(session, packet))
                        continue;
                    if (await TryHandleGroupPacketAsync(session, packet))
                        continue;
                    if (await TryHandleTaskAndEventPacketAsync(session, packet))
                        continue;
                    if (await TryHandleUserPacketAsync(session, packet))
                        continue;
                }
            }
            catch
            {
            }
            finally
            {
                sessions.TryRemove(sessionId, out _);
                if (!shutdownToken.IsCancellationRequested &&
                    session.UserId is int uid &&
                    !IsUserOnline(sessions, uid))
                {
                    await BroadcastUserStatusAsync(sessions, chatService, uid, session.Username, false);
                }
            }
        }
    }

    static Packet Notice(string text) => new()
    {
        Type = PacketType.SystemNotice,
        Sender = "Server",
        Content = text,
        SentAt = DateTime.UtcNow
    };

    static Packet NotAuthenticated() => Notice("You must log in or register first.");

    static async Task SendToUsersAsync(ConcurrentDictionary<Guid, ClientSession> sessions, IReadOnlyCollection<int> userIds, Packet packet)
    {
        foreach (ClientSession session in sessions.Values)
        {
            if (session.UserId is int id && userIds.Contains(id))
            {
                await session.SendSafeAsync(packet);
            }
        }
    }

    static HashSet<int> GetOnlineUserIds(ConcurrentDictionary<Guid, ClientSession> sessions)
    {
        var set = new HashSet<int>();
        foreach (ClientSession s in sessions.Values)
        {
            if (s.UserId is int id && !UserPresence.IsInvisible(id))
                set.Add(id);
        }
        return set;
    }

    static bool IsUserOnline(ConcurrentDictionary<Guid, ClientSession> sessions, int userId) =>
        sessions.Values.Any(s => s.UserId == userId);

    static async Task BroadcastUserStatusAsync(
        ConcurrentDictionary<Guid, ClientSession> sessions,
        ChatService chatService,
        int userId,
        string username,
        bool isOnline)
    {
        if (UserPresence.IsInvisible(userId))
            isOnline = false;

        if (!isOnline)
        {
            var offlinePacket = Packet.Create(PacketType.UserStatusChanged, new UserStatusChangedDto(userId, username, false, UserPresence.Of(userId)));
            foreach (ClientSession s in sessions.Values)
            {
                if (s.UserId is int id && id != userId)
                    await s.SendSafeAsync(offlinePacket);
            }
            return;
        }

        var viewerIds = sessions.Values
            .Where(s => s.UserId is int id && id != userId)
            .Select(s => s.UserId!.Value)
            .Distinct()
            .ToList();

        if (viewerIds.Count == 0)
            return;

        var allowedViewers = await chatService.GetAllowedOnlineViewersAsync(userId, viewerIds);
        if (allowedViewers.Count == 0)
            return;

        var onlinePacket = Packet.Create(PacketType.UserStatusChanged, new UserStatusChangedDto(userId, username, true, UserPresence.Of(userId)));
        foreach (ClientSession s in sessions.Values)
        {
            if (s.UserId is int id && allowedViewers.Contains(id))
                await s.SendSafeAsync(onlinePacket);
        }
    }

    static async Task SyncUserVisibilityAsync(
        ConcurrentDictionary<Guid, ClientSession> sessions,
        ChatService chatService,
        int userId,
        string username)
    {
        var viewerIds = sessions.Values
            .Where(s => s.UserId is int id && id != userId)
            .Select(s => s.UserId!.Value)
            .Distinct()
            .ToList();

        if (viewerIds.Count == 0)
            return;

        bool isActuallyOnline = IsUserOnline(sessions, userId) && !UserPresence.IsInvisible(userId);
        var allowedViewers = isActuallyOnline
            ? await chatService.GetAllowedOnlineViewersAsync(userId, viewerIds)
            : new HashSet<int>();

        var onlinePacket = Packet.Create(PacketType.UserStatusChanged, new UserStatusChangedDto(userId, username, true, UserPresence.Of(userId)));
        var offlinePacket = Packet.Create(PacketType.UserStatusChanged, new UserStatusChangedDto(userId, username, false, UserPresence.Of(userId)));

        foreach (ClientSession s in sessions.Values)
        {
            if (s.UserId is int id && id != userId)
                await s.SendSafeAsync(allowedViewers.Contains(id) ? onlinePacket : offlinePacket);
        }
    }

    static async Task BroadcastUsernameChangedAsync(
        ConcurrentDictionary<Guid, ClientSession> sessions,
        UserUsernameChangedDto dto)
    {
        var packet = Packet.Create(PacketType.UserUsernameChanged, dto);
        foreach (ClientSession s in sessions.Values)
        {
            if (s.UserId is not null)
            {
                await s.SendSafeAsync(packet);
            }
        }
    }

    static Task NotifyTasksUpdatedAsync(
        ConcurrentDictionary<Guid, ClientSession> sessions,
        IEnumerable<int> userIds)
    {
        var targets = userIds.Distinct().ToList();
        if (targets.Count == 0)
            return Task.CompletedTask;

        return SendToUsersAsync(
            sessions,
            targets,
            Packet.Create(PacketType.TasksUpdated, new { }));
    }
}
