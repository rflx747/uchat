using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Uchat.Shared;
using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Services;
using Uchat.Shared.Contracts;

if (args.Length < 1 || !int.TryParse(args[0], out int port) || port is < 1 or > 65535)
{
    Console.WriteLine("Usage: ./uchat_server <port>");
    return;
}

bool isDaemon = args.Length > 1 && args[1] == "--daemon";
if (!isDaemon)
{
    string? exePath = Environment.ProcessPath;
    if (string.IsNullOrEmpty(exePath))
    {
        Console.WriteLine("Error: Cannot determine executable path.");
        return;
    }

    var startInfo = new ProcessStartInfo
    {
        FileName = exePath,
        Arguments = $"{port} --daemon",
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };

    try
    {
        using var testListener = new TcpListener(IPAddress.Any, port);
        testListener.Start();
        testListener.Stop();
    }
    catch (SocketException)
    {
        Console.WriteLine($"Error: Port {port} is already in use.");
        return;
    }

    var daemonProcess = Process.Start(startInfo);
    if (daemonProcess != null)
    {
        Console.WriteLine($"uchat_server started as daemon. PID: {daemonProcess.Id}");
    }
    return;
}

await using (var db = new AppDbContext())
{
    await db.Database.MigrateAsync();
}

var sessions = new ConcurrentDictionary<Guid, ClientSession>();
var authService = new AuthService();
var chatService = new ChatService();
var eventService = new EventService(); 
var taskService = new TaskService();
using var shutdownCts = new CancellationTokenSource();
using var listener = new TcpListener(IPAddress.Any, port);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdownCts.Cancel();
    listener.Stop();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    shutdownCts.Cancel();
    listener.Stop();
};

listener.Start();

while (!shutdownCts.Token.IsCancellationRequested)
{
    TcpClient tcpClient;
    try
    {
        tcpClient = await listener.AcceptTcpClientAsync(shutdownCts.Token);
    }
    catch (OperationCanceledException)
    {
        break;
    }
    catch (ObjectDisposedException)
    {
        break;
    }

    _ = HandleClientAsync(tcpClient, sessions, authService, chatService, eventService, taskService, shutdownCts.Token);
}

static async Task HandleClientAsync(
    TcpClient tcpClient,
    ConcurrentDictionary<Guid, ClientSession> sessions,
    AuthService authService,
    ChatService chatService,
    EventService eventService,
    TaskService taskService,
    CancellationToken shutdownToken)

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

                if (packet.Type == PacketType.GetChatsRequest)
                {
                    var res = session.UserId is null
                        ? new GetChatsResponseDto(false, "Not authorized.")
                        : await chatService.GetUserChatsAsync(session.UserId.Value, GetOnlineUserIds(sessions));

                    await session.SendSafeAsync(Packet.Create(PacketType.GetChatsResponse, res));
                    continue;
                }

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
                
                if (packet.Type == PacketType.CreateEventRequest)
                {
                    CreateEventResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new CreateEventResponseDto(false, "Not authorized.");
                    }
                    else
                    {
                        var req = packet.GetPayload<CreateEventRequestDto>();
                        res = req is null
                            ? new CreateEventResponseDto(false, "Invalid request payload.")
                            : await eventService.CreateAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.CreateEventResponse, res));
                    continue;
                }

                if (packet.Type == PacketType.GetEventsRequest)
                {
                    GetEventsResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new GetEventsResponseDto(false, "Not authorized.");
                    }
                    else
                    {
                        var req = packet.GetPayload<GetEventsRequestDto>();
                        res = req is null
                            ? new GetEventsResponseDto(false, "Invalid request payload.")
                            : await eventService.GetAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.GetEventsResponse, res));
                    continue;
                }

                if (packet.Type == PacketType.DeleteEventRequest)
                {
                    DeleteEventResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new DeleteEventResponseDto(false, "Not authorized.");
                    }
                    else
                    {
                        var req = packet.GetPayload<DeleteEventRequestDto>();
                        res = req is null
                            ? new DeleteEventResponseDto(false, "Invalid request payload.")
                            : await eventService.DeleteAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteEventResponse, res));
                    continue;
                }

                if (packet.Type == PacketType.GetMyGroupsRequest)
                {
                    var res = session.UserId is not int userId
                        ? new GetMyGroupsResponseDto(false, "Not authorized.")
                        : await eventService.GetMyGroupsAsync(userId);

                    await session.SendSafeAsync(Packet.Create(PacketType.GetMyGroupsResponse, res));
                    continue;
                }

                if (packet.Type == PacketType.GetTasksRequest)
                {
                    GetTasksResponseDto res;
                    if (session.UserId is not int userId)
                        res = new GetTasksResponseDto(false, "Not authorized.", new List<TaskItemDto>());
                    else
                        res = await taskService.GetTasksAsync(userId);

                    await session.SendSafeAsync(Packet.Create(PacketType.GetTasksResponse, res));
                    continue;
                }

                if (packet.Type == PacketType.CreateTaskRequest)
                {
                    CreateTaskResponseDto res;
                    CreateTaskRequestDto? req = null;
                    if (session.UserId is not int userId)
                    {
                        res = new CreateTaskResponseDto(false, "Not authorized.", null);
                    }
                    else
                    {
                        req = packet.GetPayload<CreateTaskRequestDto>();
                        res = req is null
                            ? new CreateTaskResponseDto(false, "Invalid request payload.", null)
                            : await taskService.CreateTaskAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.CreateTaskResponse, res));

                    if (res.Success && req?.ChatId is int taskChatId)
                    {
                        var targetIds = await taskService.GetChatMemberIdsAsync(taskChatId);
                        await NotifyTasksUpdatedAsync(sessions, targetIds);
                    }
                    continue;
                }

                if (packet.Type == PacketType.UpdateTaskRequest)
                {
                    UpdateTaskResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new UpdateTaskResponseDto(false, "Not authorized.", null);
                    }
                    else
                    {
                        var req = packet.GetPayload<UpdateTaskRequestDto>();
                        res = req is null
                            ? new UpdateTaskResponseDto(false, "Invalid request payload.", null)
                            : await taskService.UpdateTaskAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.UpdateTaskResponse, res));
                    if (res.Success && session.UserId is int updateUserId && res.Task is not null)
                    {
                        var targetIds = await taskService.GetTaskWatcherUserIdsAsync(res.Task.Id, updateUserId);
                        await NotifyTasksUpdatedAsync(sessions, targetIds);
                    }
                    continue;
                }

                if (packet.Type == PacketType.DeleteTaskRequest)
                {
                    DeleteTaskResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new DeleteTaskResponseDto(false, "Not authorized.", 0);
                    }
                    else
                    {
                        var req = packet.GetPayload<DeleteTaskRequestDto>();
                        res = req is null
                            ? new DeleteTaskResponseDto(false, "Invalid request payload.", 0)
                            : await taskService.DeleteTaskAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteTaskResponse, res));
                    continue;
                }

                if (packet.Type == PacketType.SubmitTaskRequest)
                {
                    SubmitTaskResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new SubmitTaskResponseDto(false, "Not authorized.", null);
                    }
                    else
                    {
                        var req = packet.GetPayload<SubmitTaskRequestDto>();
                        res = req is null
                            ? new SubmitTaskResponseDto(false, "Invalid request payload.", null)
                            : await taskService.SubmitTaskAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.SubmitTaskResponse, res));
                    if (res.Success && session.UserId is int submitUserId && res.Task is not null)
                    {
                        var targetIds = await taskService.GetTaskWatcherUserIdsAsync(res.Task.Id, submitUserId);
                        await NotifyTasksUpdatedAsync(sessions, targetIds);
                    }
                    continue;
                }

                if (packet.Type == PacketType.UploadTaskFileRequest)
                {
                    UploadTaskFileResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new UploadTaskFileResponseDto(false, "Not authorized.");
                    }
                    else
                    {
                        var req = packet.GetPayload<UploadTaskFileRequestDto>();
                        res = req is null
                            ? new UploadTaskFileResponseDto(false, "Invalid request payload.")
                            : await taskService.UploadTaskFileAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.UploadTaskFileResponse, res));
                    if (res.Success && session.UserId is int uploadUserId && res.Task is not null && res.Task.Submitted)
                    {
                        var targetIds = await taskService.GetTaskWatcherUserIdsAsync(res.Task.Id, uploadUserId);
                        await NotifyTasksUpdatedAsync(sessions, targetIds);
                    }
                    continue;
                }

                if (packet.Type == PacketType.DownloadTaskFileRequest)
                {
                    DownloadTaskFileResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new DownloadTaskFileResponseDto(false, "Not authorized.");
                    }
                    else
                    {
                        var req = packet.GetPayload<DownloadTaskFileRequestDto>();
                        res = req is null
                            ? new DownloadTaskFileResponseDto(false, "Invalid request payload.")
                            : await taskService.DownloadTaskFileAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.DownloadTaskFileResponse, res));
                    continue;
                }

                if (packet.Type == PacketType.GetAssignedTasksRequest)
                {
                    GetAssignedTasksResponseDto res = session.UserId is not int userId
                        ? new GetAssignedTasksResponseDto(false, "Not authorized.")
                        : await taskService.GetAssignedTasksAsync(userId);

                    await session.SendSafeAsync(Packet.Create(PacketType.GetAssignedTasksResponse, res));
                    continue;
                }

                if (packet.Type == PacketType.ReviewTaskRequest)
                {
                    ReviewTaskResponseDto res;
                    if (session.UserId is not int userId)
                    {
                        res = new ReviewTaskResponseDto(false, "Not authorized.");
                    }
                    else
                    {
                        var req = packet.GetPayload<ReviewTaskRequestDto>();
                        res = req is null
                            ? new ReviewTaskResponseDto(false, "Invalid request payload.")
                            : await taskService.ReviewTaskAsync(userId, req);
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.ReviewTaskResponse, res));
                    if (res.Success && session.UserId is int reviewUserId && res.Submission is not null)
                    {
                        var targetIds = await taskService.GetTaskWatcherUserIdsAsync(res.Submission.TaskId, reviewUserId);
                        await NotifyTasksUpdatedAsync(sessions, targetIds);
                    }
                    continue;
                }

                if (packet.Type == PacketType.DeleteAssignedTaskRequest)
                {
                    DeleteAssignedTaskResponseDto res;
                    var notifyUserIds = new List<int>();

                    if (session.UserId is not int userId)
                    {
                        res = new DeleteAssignedTaskResponseDto(false, "Not authorized.");
                    }
                    else
                    {
                        var req = packet.GetPayload<DeleteAssignedTaskRequestDto>();
                        if (req is null)
                        {
                            res = new DeleteAssignedTaskResponseDto(false, "Invalid request payload.");
                        }
                        else
                        {
                            (res, notifyUserIds) = await taskService.DeleteAssignedTaskAsync(userId, req);
                        }
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.DeleteAssignedTaskResponse, res));

                    if (res.Success && notifyUserIds.Count > 0)
                    {
                        await NotifyTasksUpdatedAsync(sessions, notifyUserIds);
                    }
                    continue;
                }

                if (packet.Type == PacketType.UpdateAssignedTaskRequest)
                {
                    UpdateAssignedTaskResponseDto res;
                    var notifyUserIds = new List<int>();

                    if (session.UserId is not int userId)
                    {
                        res = new UpdateAssignedTaskResponseDto(false, "Not authorized.");
                    }
                    else
                    {
                        var req = packet.GetPayload<UpdateAssignedTaskRequestDto>();
                        if (req is null)
                        {
                            res = new UpdateAssignedTaskResponseDto(false, "Invalid request payload.");
                        }
                        else
                        {
                            (res, notifyUserIds) = await taskService.UpdateAssignedTaskAsync(userId, req);
                        }
                    }

                    await session.SendSafeAsync(Packet.Create(PacketType.UpdateAssignedTaskResponse, res));

                    if (res.Success && notifyUserIds.Count > 0)
                    {
                        await NotifyTasksUpdatedAsync(sessions, notifyUserIds);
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

sealed class ClientSession(Guid id, NetworkStream stream) : IDisposable
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private int _disposed;

    public Guid Id { get; } = id;
    public string Username { get; set; } = string.Empty;
    public int? UserId { get; set; }

    public async Task SendSafeAsync(Packet packet)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        bool lockAcquired = false;
        try
        {
            await _writeLock.WaitAsync();
            lockAcquired = true;

            if (Volatile.Read(ref _disposed) != 0)
                return;

            await PacketTransport.SendPacketAsync(stream, packet);
        }
        catch
        {
        }
        finally
        {
            if (lockAcquired)
            {
                try
                {
                    _writeLock.Release();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _writeLock.Dispose();
    }
}
