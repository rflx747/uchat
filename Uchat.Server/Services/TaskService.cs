using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public class TaskService
{
    private const int MaxTitleLength = 120;
    private const int MaxSubjectLength = 100;
    private const int MaxDescriptionLength = 2000;

    public async Task<GetTasksResponseDto> GetTasksAsync(int userId)
    {
        await using var db = new AppDbContext();

        var items = await db.Tasks
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderBy(t => t.DueDate)
            .ThenBy(t => t.Id)
            .Select(t => ToDto(t))
            .ToListAsync();

        return new GetTasksResponseDto(true, null, items);
    }

    public async Task<CreateTaskResponseDto> CreateTaskAsync(int userId, CreateTaskRequestDto dto)
    {
        var error = Validate(dto.Title, dto.Subject, dto.Description, out var title, out var subject, out var description);
        if (error is not null)
            return new CreateTaskResponseDto(false, error, null);

        await using var db = new AppDbContext();

        var entity = new UserTask
        {
            UserId = userId,
            Title = title,
            Subject = subject,
            Description = description,
            DueDate = NormalizeDate(dto.DueDate),
            Submitted = false,
            Attachment = string.Empty,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.Tasks.Add(entity);
        await db.SaveChangesAsync();

        return new CreateTaskResponseDto(true, null, ToDto(entity));
    }

    public async Task<UpdateTaskResponseDto> UpdateTaskAsync(int userId, UpdateTaskRequestDto dto)
    {
        var error = Validate(dto.Title, dto.Subject, dto.Description, out var title, out var subject, out var description);
        if (error is not null)
            return new UpdateTaskResponseDto(false, error, null);

        await using var db = new AppDbContext();

        var entity = await db.Tasks.FirstOrDefaultAsync(t => t.Id == dto.TaskId && t.UserId == userId);
        if (entity is null)
            return new UpdateTaskResponseDto(false, "Task not found.", null);

        entity.Title = title;
        entity.Subject = subject;
        entity.Description = description;
        entity.DueDate = NormalizeDate(dto.DueDate);
        entity.Attachment = dto.Attachment?.Trim() ?? string.Empty;

        await db.SaveChangesAsync();

        return new UpdateTaskResponseDto(true, null, ToDto(entity));
    }

    public async Task<DeleteTaskResponseDto> DeleteTaskAsync(int userId, DeleteTaskRequestDto dto)
    {
        await using var db = new AppDbContext();

        var entity = await db.Tasks.FirstOrDefaultAsync(t => t.Id == dto.TaskId && t.UserId == userId);
        if (entity is null)
            return new DeleteTaskResponseDto(false, "Task not found.", dto.TaskId);

        db.Tasks.Remove(entity);
        await db.SaveChangesAsync();

        return new DeleteTaskResponseDto(true, null, dto.TaskId);
    }

    public async Task<SubmitTaskResponseDto> SubmitTaskAsync(int userId, SubmitTaskRequestDto dto)
    {
        await using var db = new AppDbContext();

        var entity = await db.Tasks.FirstOrDefaultAsync(t => t.Id == dto.TaskId && t.UserId == userId);
        if (entity is null)
            return new SubmitTaskResponseDto(false, "Task not found.", null);

        entity.Submitted = true;
        if (!string.IsNullOrWhiteSpace(dto.Attachment))
            entity.Attachment = dto.Attachment.Trim();

        await db.SaveChangesAsync();

        return new SubmitTaskResponseDto(true, null, ToDto(entity));
    }

    private static string? Validate(
        string? rawTitle,
        string? rawSubject,
        string? rawDescription,
        out string title,
        out string subject,
        out string description)
    {
        title = rawTitle?.Trim() ?? string.Empty;
        subject = rawSubject?.Trim() ?? string.Empty;
        description = rawDescription?.Trim() ?? string.Empty;

        if (title.Length == 0)
            return "Enter a task title.";
        if (title.Length > MaxTitleLength)
            return $"Title is too long (max {MaxTitleLength} characters).";
        if (subject.Length > MaxSubjectLength)
            return $"Subject is too long (max {MaxSubjectLength} characters).";
        if (description.Length > MaxDescriptionLength)
            return $"Description is too long (max {MaxDescriptionLength} characters).";

        return null;
    }

    private static DateTime NormalizeDate(DateTime value)
        => DateTime.SpecifyKind(value.Date, DateTimeKind.Unspecified);

    private static TaskItemDto ToDto(UserTask t) => new(
        t.Id,
        t.Title,
        t.Subject,
        t.Description,
        NormalizeDate(t.DueDate),
        t.Submitted,
        t.Attachment);
}