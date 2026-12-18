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
    private async Task<bool> TryHandleTaskAndEventPacketAsync(ClientSession session, Packet packet)
    {
        do
        {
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

            return false;
        } while (false);

        return true;
    }
}
