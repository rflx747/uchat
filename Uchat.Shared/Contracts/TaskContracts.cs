namespace Uchat.Shared.Contracts;

public sealed record TaskItemDto(
    int Id,
    string Title,
    string Subject,
    string Description,
    DateTime DueDate,
    bool Submitted,
    string Attachment,
    bool IsAssigned = false);

public sealed record GetTasksRequestDto();

public sealed record GetTasksResponseDto(
    bool Success,
    string? Error,
    List<TaskItemDto> Tasks);

public sealed record CreateTaskRequestDto(
    string Title,
    string Subject,
    string Description,
    DateTime DueDate,
    int? ChatId = null,
    bool AssignToGroup = false);

public sealed record CreateTaskResponseDto(
    bool Success,
    string? Error = null,
    TaskItemDto? Task = null,
    int CreatedCount = 0);

public sealed record UpdateTaskRequestDto(
    int TaskId,
    string Title,
    string Subject,
    string Description,
    DateTime DueDate,
    string Attachment);

public sealed record UpdateTaskResponseDto(
    bool Success,
    string? Error,
    TaskItemDto? Task);

public sealed record DeleteTaskRequestDto(int TaskId);

public sealed record DeleteTaskResponseDto(
    bool Success,
    string? Error,
    int TaskId);

public sealed record SubmitTaskRequestDto(
    int TaskId,
    string Attachment);

public sealed record SubmitTaskResponseDto(
    bool Success,
    string? Error,
    TaskItemDto? Task);

public sealed record UploadTaskFileRequestDto(
    int TaskId,
    string FileName,
    string Base64Data);

public sealed record UploadTaskFileResponseDto(
    bool Success,
    string? Error = null,
    TaskItemDto? Task = null);

public sealed record DownloadTaskFileRequestDto(int TaskId);

public sealed record DownloadTaskFileResponseDto(
    bool Success,
    string? Error = null,
    string? FileName = null,
    string? Base64Data = null);