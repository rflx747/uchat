namespace Uchat.Shared.Contracts;

public sealed record TaskItemDto(
    int Id,
    string Title,
    string Subject,
    string Description,
    DateTime DueDate,
    bool Submitted,
    string Attachment,
    bool IsAssigned = false,
    string ReviewStatus = "",
    string? ReviewComment = null,
    string MaterialFileName = "");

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
    bool AssignToGroup = false,
    string? MaterialFileName = null,
    string? MaterialBase64 = null);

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

public sealed record DownloadTaskFileRequestDto(int TaskId, bool IsMaterial = false);

public sealed record DownloadTaskFileResponseDto(
    bool Success,
    string? Error = null,
    string? FileName = null,
    string? Base64Data = null);

public sealed record AssignedSubmissionDto(
    int TaskId,
    int StudentUserId,
    string StudentName,
    bool Submitted,
    string ReviewStatus,
    string? ReviewComment,
    string Attachment,
    DateTime? SubmittedAtUtc);

public sealed record AssignedTaskGroupDto(
    string AssignmentKey,
    int? ChatId,
    string GroupName,
    string Title,
    string Subject,
    string Description,
    DateTime DueDate,
    DateTime CreatedAtUtc,
    int TotalCount,
    int SubmittedCount,
    int AcceptedCount,
    int ReturnedCount,
    List<AssignedSubmissionDto> Submissions,
    string MaterialFileName = "");

public sealed record GetAssignedTasksResponseDto(
    bool Success,
    string? Error = null,
    bool CanManageTasks = false,
    List<AssignedTaskGroupDto>? Groups = null);

public sealed record ReviewTaskRequestDto(
    int TaskId,
    bool Accept,
    string? Comment = null);

public sealed record ReviewTaskResponseDto(
    bool Success,
    string? Error = null,
    AssignedSubmissionDto? Submission = null);

public sealed record DeleteAssignedTaskRequestDto(
    string AssignmentKey);

public sealed record DeleteAssignedTaskResponseDto(
    bool Success,
    string? Error = null,
    int DeletedCount = 0);

public sealed record UpdateAssignedTaskRequestDto(
    string AssignmentKey,
    string Title,
    string Subject,
    string Description,
    DateTime DueDate,
    string? MaterialFileName = null,
    string? MaterialBase64 = null,
    bool RemoveMaterial = false);

public sealed record UpdateAssignedTaskResponseDto(
    bool Success,
    string? Error = null,
    int UpdatedCount = 0);

