using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    public event Action? TasksUpdated;
    private TaskCompletionSource<GetTasksResponseDto>? _getTasksTcs;
    private TaskCompletionSource<CreateTaskResponseDto>? _createTaskTcs;
    private TaskCompletionSource<UpdateTaskResponseDto>? _updateTaskTcs;
    private TaskCompletionSource<DeleteTaskResponseDto>? _deleteTaskTcs;
    private TaskCompletionSource<SubmitTaskResponseDto>? _submitTaskTcs;
    private TaskCompletionSource<UploadTaskFileResponseDto>? _uploadTaskFileTcs;
    private TaskCompletionSource<DownloadTaskFileResponseDto>? _downloadTaskFileTcs;
    private TaskCompletionSource<GetAssignedTasksResponseDto>? _getAssignedTasksTcs;
    private TaskCompletionSource<ReviewTaskResponseDto>? _reviewTaskTcs;
    private TaskCompletionSource<DeleteAssignedTaskResponseDto>? _deleteAssignedTaskTcs;
    private TaskCompletionSource<UpdateAssignedTaskResponseDto>? _updateAssignedTaskTcs;
    

    private void TryHandleTaskPacket(Packet packet)
    {
        switch (packet.Type)
        {
            case PacketType.GetTasksResponse:
                if (packet.GetPayload<GetTasksResponseDto>() is { } getRes)
                    Interlocked.Exchange(ref _getTasksTcs, null)?.TrySetResult(getRes);
                break;

            case PacketType.CreateTaskResponse:
                if (packet.GetPayload<CreateTaskResponseDto>() is { } createRes)
                    Interlocked.Exchange(ref _createTaskTcs, null)?.TrySetResult(createRes);
                break;

            case PacketType.UpdateTaskResponse:
                if (packet.GetPayload<UpdateTaskResponseDto>() is { } updateRes)
                    Interlocked.Exchange(ref _updateTaskTcs, null)?.TrySetResult(updateRes);
                break;

            case PacketType.DeleteTaskResponse:
                if (packet.GetPayload<DeleteTaskResponseDto>() is { } deleteRes)
                    Interlocked.Exchange(ref _deleteTaskTcs, null)?.TrySetResult(deleteRes);
                break;

            case PacketType.SubmitTaskResponse:
                if (packet.GetPayload<SubmitTaskResponseDto>() is { } submitRes)
                    Interlocked.Exchange(ref _submitTaskTcs, null)?.TrySetResult(submitRes);
                break;

            case PacketType.UploadTaskFileResponse:
                if (packet.GetPayload<UploadTaskFileResponseDto>() is { } uploadRes)
                    Interlocked.Exchange(ref _uploadTaskFileTcs, null)?.TrySetResult(uploadRes);
                break;

            case PacketType.DownloadTaskFileResponse:
                if (packet.GetPayload<DownloadTaskFileResponseDto>() is { } downloadRes)
                    Interlocked.Exchange(ref _downloadTaskFileTcs, null)?.TrySetResult(downloadRes);
                break;

            case PacketType.GetAssignedTasksResponse:
                if (packet.GetPayload<GetAssignedTasksResponseDto>() is { } assignedRes)
                    Interlocked.Exchange(ref _getAssignedTasksTcs, null)?.TrySetResult(assignedRes);
                break;

            case PacketType.ReviewTaskResponse:
                if (packet.GetPayload<ReviewTaskResponseDto>() is { } reviewRes)
                    Interlocked.Exchange(ref _reviewTaskTcs, null)?.TrySetResult(reviewRes);
                break;

            case PacketType.TasksUpdated:
                TasksUpdated?.Invoke();
                break;

            case PacketType.DeleteAssignedTaskResponse:
            {
                var res = packet.GetPayload<DeleteAssignedTaskResponseDto>()
                    ?? new DeleteAssignedTaskResponseDto(false, "Invalid response.");
                _deleteAssignedTaskTcs?.TrySetResult(res);
                _deleteAssignedTaskTcs = null;
                break;
            }

            case PacketType.UpdateAssignedTaskResponse:
            {
                var res = packet.GetPayload<UpdateAssignedTaskResponseDto>()
                    ?? new UpdateAssignedTaskResponseDto(false, "Invalid response.");
                _updateAssignedTaskTcs?.TrySetResult(res);
                _updateAssignedTaskTcs = null;
                break;
            }
        }
    }

    private void CancelPendingTaskRequests()
    {
        Interlocked.Exchange(ref _getTasksTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _createTaskTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _updateTaskTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _deleteTaskTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _submitTaskTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _uploadTaskFileTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _downloadTaskFileTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _getAssignedTasksTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _reviewTaskTcs, null)?.TrySetCanceled();
    }

    public async Task<GetTasksResponseDto> GetTasksAsync()
    {
        var tcs = new TaskCompletionSource<GetTasksResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getTasksTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetTasksRequest, new GetTasksRequestDto());
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getTasksTcs, null);
            return new GetTasksResponseDto(false, "Cannot connect to server.", new List<TaskItemDto>());
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new GetTasksResponseDto(false, "Server response timeout.", new List<TaskItemDto>());
        }
    }

    public async Task<CreateTaskResponseDto> CreateTaskAsync(
     string title,
     string subject,
     string description,
     DateTime dueDate,
     int? chatId = null,
     bool assignToGroup = false,
     string? materialFileName = null,
     string? materialBase64 = null)
     {
        var tcs = new TaskCompletionSource<CreateTaskResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _createTaskTcs, tcs)?.TrySetCanceled();

        var cleanDate = DateTime.SpecifyKind(dueDate.Date, DateTimeKind.Unspecified);
        var packet = Packet.Create(
            PacketType.CreateTaskRequest,
            new CreateTaskRequestDto(title, subject, description, cleanDate, chatId, assignToGroup, materialFileName, materialBase64));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _createTaskTcs, null);
            return new CreateTaskResponseDto(false, "Cannot connect to server.", null);
        }

        try
        {
            var timeout = string.IsNullOrWhiteSpace(materialBase64)
                ? TimeSpan.FromSeconds(5)
                : TimeSpan.FromSeconds(30);
            return await tcs.Task.WaitAsync(timeout);
        }
        catch
        {
            return new CreateTaskResponseDto(false, "Server response timeout.", null);
        }
     }

    public async Task<UpdateTaskResponseDto> UpdateTaskAsync(int taskId, string title, string subject, string description, DateTime dueDate, string attachment)
    {
        var tcs = new TaskCompletionSource<UpdateTaskResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _updateTaskTcs, tcs)?.TrySetCanceled();

        var cleanDate = DateTime.SpecifyKind(dueDate.Date, DateTimeKind.Unspecified);
        var packet = Packet.Create(PacketType.UpdateTaskRequest, new UpdateTaskRequestDto(taskId, title, subject, description, cleanDate, attachment));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _updateTaskTcs, null);
            return new UpdateTaskResponseDto(false, "Cannot connect to server.", null);
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new UpdateTaskResponseDto(false, "Server response timeout.", null);
        }
    }

    public async Task<DeleteTaskResponseDto> DeleteTaskAsync(int taskId)
    {
        var tcs = new TaskCompletionSource<DeleteTaskResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _deleteTaskTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.DeleteTaskRequest, new DeleteTaskRequestDto(taskId));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _deleteTaskTcs, null);
            return new DeleteTaskResponseDto(false, "Cannot connect to server.", taskId);
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new DeleteTaskResponseDto(false, "Server response timeout.", taskId);
        }
    }

    public async Task<SubmitTaskResponseDto> SubmitTaskAsync(int taskId, string attachment)
    {
        var tcs = new TaskCompletionSource<SubmitTaskResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _submitTaskTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.SubmitTaskRequest, new SubmitTaskRequestDto(taskId, attachment));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _submitTaskTcs, null);
            return new SubmitTaskResponseDto(false, "Cannot connect to server.", null);
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            return new SubmitTaskResponseDto(false, "Server response timeout.", null);
        }
    }

    public async Task<UploadTaskFileResponseDto> UploadTaskFileAsync(int taskId, string fileName, string base64Data)
    {
        var tcs = new TaskCompletionSource<UploadTaskFileResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _uploadTaskFileTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.UploadTaskFileRequest, new UploadTaskFileRequestDto(taskId, fileName, base64Data));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _uploadTaskFileTcs, null);
            return new UploadTaskFileResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch
        {
            return new UploadTaskFileResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<DownloadTaskFileResponseDto> DownloadTaskFileAsync(int taskId, bool isMaterial = false)
    {
        var tcs = new TaskCompletionSource<DownloadTaskFileResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _downloadTaskFileTcs, tcs)?.TrySetCanceled();

       var packet = Packet.Create(PacketType.DownloadTaskFileRequest, new DownloadTaskFileRequestDto(taskId, isMaterial));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _downloadTaskFileTcs, null);
            return new DownloadTaskFileResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch
        {
            return new DownloadTaskFileResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<GetAssignedTasksResponseDto> GetAssignedTasksAsync()
    {
        var tcs = new TaskCompletionSource<GetAssignedTasksResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _getAssignedTasksTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.GetAssignedTasksRequest, new { });
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _getAssignedTasksTcs, null);
            return new GetAssignedTasksResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch
        {
            return new GetAssignedTasksResponseDto(false, "Server response timeout.");
        }
    }

    public async Task<ReviewTaskResponseDto> ReviewTaskAsync(int taskId, bool accept, string? comment = null)
    {
        var tcs = new TaskCompletionSource<ReviewTaskResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _reviewTaskTcs, tcs)?.TrySetCanceled();

        var packet = Packet.Create(PacketType.ReviewTaskRequest, new ReviewTaskRequestDto(taskId, accept, comment));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _reviewTaskTcs, null);
            return new ReviewTaskResponseDto(false, "Cannot connect to server.");
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch
        {
            return new ReviewTaskResponseDto(false, "Server response timeout.");
        }
    }

    public Task<DeleteAssignedTaskResponseDto> DeleteAssignedTaskAsync(string assignmentKey)
    {
        var tcs = new TaskCompletionSource<DeleteAssignedTaskResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        _deleteAssignedTaskTcs = tcs;

        var packet = Packet.Create(
            PacketType.DeleteAssignedTaskRequest,
            new DeleteAssignedTaskRequestDto(assignmentKey));

        _ = SendAsync(packet);
        return tcs.Task;
    }

    public Task<UpdateAssignedTaskResponseDto> UpdateAssignedTaskAsync(
     string assignmentKey,
     string title,
     string subject,
     string description,
     DateTime dueDate,
     string? materialFileName = null,
     string? materialBase64 = null,
     bool removeMaterial = false)
    {
        var tcs = new TaskCompletionSource<UpdateAssignedTaskResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        _updateAssignedTaskTcs = tcs;

        var packet = Packet.Create(
            PacketType.UpdateAssignedTaskRequest,
            new UpdateAssignedTaskRequestDto(
                assignmentKey,
                title,
                subject,
                description,
                dueDate,
                materialFileName,
                materialBase64,
                removeMaterial));

        _ = SendAsync(packet);
        return tcs.Task;
    }
}
