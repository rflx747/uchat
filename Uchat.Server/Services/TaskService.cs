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

        List<int> targetUserIds;

        if (dto.ChatId.HasValue)
        {
            var chat = await db.Chats
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == dto.ChatId.Value);

            if (chat is null)
                return new CreateTaskResponseDto(false, "Chat not found.", null);

            var members = await db.ChatMembers
                .AsNoTracking()
                .Where(m => m.ChatId == chat.Id)
                .ToListAsync();

            var currentMember = members.FirstOrDefault(m => m.UserId == userId);
            if (currentMember is null)
                return new CreateTaskResponseDto(false, "Access denied.", null);

            var isAdmin = string.Equals(currentMember.Role, "Admin", StringComparison.OrdinalIgnoreCase);

            // Если предмет не указан, для группы подставляем её название
            if (chat.IsGroup && string.IsNullOrWhiteSpace(subject) && !string.IsNullOrWhiteSpace(chat.Title))
            {
                subject = chat.Title.Trim();
                if (subject.Length > MaxSubjectLength)
                    subject = subject[..MaxSubjectLength];
            }

            if (!chat.IsGroup)
            {
                // Личка — только для себя
                targetUserIds = new List<int> { userId };
            }
            else if (chat.IsStudyGroup)
            {
                // Study group: Admin (Teacher) -> всем студентам; Student -> только себе
                if (isAdmin)
                {
                    targetUserIds = members
                        .Where(m => !string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase))
                        .Select(m => m.UserId)
                        .Distinct()
                        .ToList();

                    if (targetUserIds.Count == 0)
                        return new CreateTaskResponseDto(false, "There are no students in this study group yet.", null);
                }
                else
                {
                    targetUserIds = new List<int> { userId };
                }
            }
            else
            {
                // Regular group: Admin + галочка -> всей группе; иначе -> только себе
                targetUserIds = isAdmin && dto.AssignToGroup
                    ? members.Select(m => m.UserId).Distinct().ToList()
                    : new List<int> { userId };
            }
        }
        else
        {
            targetUserIds = new List<int> { userId };
        }

        var dueDate = NormalizeDate(dto.DueDate);
        var now = DateTime.UtcNow;

        var entities = targetUserIds.Select(targetId => new UserTask
        {
            UserId = targetId,
            CreatedByUserId = userId,
            Title = title,
            Subject = subject,
            Description = description,
            DueDate = dueDate,
            Submitted = false,
            Attachment = string.Empty,
            CreatedAtUtc = now
        }).ToList();

        db.Tasks.AddRange(entities);
        await db.SaveChangesAsync();

        var ownEntity = entities.FirstOrDefault(e => e.UserId == userId);
        return new CreateTaskResponseDto(
            true,
            null,
            ownEntity is null ? null : ToDto(ownEntity),
            entities.Count);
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

        bool isAssigned = entity.CreatedByUserId is not null && entity.CreatedByUserId != userId;
        if (isAssigned)
        {
            bool coreChanged =
                !string.Equals(entity.Title, title, StringComparison.Ordinal) ||
                !string.Equals(entity.Subject, subject, StringComparison.Ordinal) ||
                !string.Equals(entity.Description, description, StringComparison.Ordinal) ||
                NormalizeDate(entity.DueDate) != NormalizeDate(dto.DueDate);

            if (coreChanged)
                return new UpdateTaskResponseDto(false, "You cannot edit an assigned task.", null);

            if (entity.Submitted)
                return new UpdateTaskResponseDto(false, "Cannot modify attachment of a submitted task.", null);

            entity.Attachment = dto.Attachment?.Trim() ?? string.Empty;
            await db.SaveChangesAsync();

            return new UpdateTaskResponseDto(true, null, ToDto(entity));
        }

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

        if (entity.CreatedByUserId is not null && entity.CreatedByUserId != userId)
            return new DeleteTaskResponseDto(false, "You cannot delete an assigned task.", dto.TaskId);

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
        t.Attachment,
        t.CreatedByUserId is not null && t.CreatedByUserId != t.UserId);
}