using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    private TaskCompletionSource<GetTasksResponseDto>? _getTasksTcs;
    private TaskCompletionSource<CreateTaskResponseDto>? _createTaskTcs;
    private TaskCompletionSource<UpdateTaskResponseDto>? _updateTaskTcs;
    private TaskCompletionSource<DeleteTaskResponseDto>? _deleteTaskTcs;
    private TaskCompletionSource<SubmitTaskResponseDto>? _submitTaskTcs;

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
        }
    }

    private void CancelPendingTaskRequests()
    {
        Interlocked.Exchange(ref _getTasksTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _createTaskTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _updateTaskTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _deleteTaskTcs, null)?.TrySetCanceled();
        Interlocked.Exchange(ref _submitTaskTcs, null)?.TrySetCanceled();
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

    public async Task<CreateTaskResponseDto> CreateTaskAsync(string title, string subject, string description, DateTime dueDate, int? chatId = null, bool assignToGroup = false)
    {
        var tcs = new TaskCompletionSource<CreateTaskResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _createTaskTcs, tcs)?.TrySetCanceled();

        var cleanDate = DateTime.SpecifyKind(dueDate.Date, DateTimeKind.Unspecified);
        var packet = Packet.Create(PacketType.CreateTaskRequest, new CreateTaskRequestDto(title, subject, description, cleanDate, chatId, assignToGroup));
        if (!await SendAsync(packet))
        {
            Interlocked.Exchange(ref _createTaskTcs, null);
            return new CreateTaskResponseDto(false, "Cannot connect to server.", null);
        }

        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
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
}