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
    private const int MaxFileSizeBytes = 10 * 1024 * 1024;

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
                // Regular group: Admin + галочка -> всем остальным участникам; иначе -> только себе
                if (isAdmin && dto.AssignToGroup)
                {
                    targetUserIds = members
                        .Where(m => m.UserId != userId)
                        .Select(m => m.UserId)
                        .Distinct()
                        .ToList();

                    if (targetUserIds.Count == 0)
                        return new CreateTaskResponseDto(false, "There are no other members in this group yet.", null);
                }
                else
                {
                    targetUserIds = new List<int> { userId };
                }
            }
        }
        else
        {
            targetUserIds = new List<int> { userId };
        }

        var dueDate = NormalizeDate(dto.DueDate);

        var now = DateTime.UtcNow;
        var assignmentKey = dto.ChatId.HasValue && targetUserIds.Any(id => id != userId)
            ? Guid.NewGuid().ToString("N")
            : null;
        
        string materialFileName = string.Empty;
        string? materialStoredName = null;
        long? materialSize = null;

        if (!string.IsNullOrWhiteSpace(dto.MaterialBase64))
        {
            var fileError = ValidateUploadedFile(
                dto.MaterialFileName,
                dto.MaterialBase64,
                out var parsedName,
                out var fileBytes);
            if (fileError is not null)
                return new CreateTaskResponseDto(false, fileError, null);

            materialFileName = parsedName;
            materialStoredName = await SaveUploadedFileAsync(parsedName, fileBytes);
            materialSize = fileBytes.Length;
        }

        var entities = targetUserIds.Select(targetId => new UserTask
        {
            UserId = targetId,
            CreatedByUserId = userId,
            ChatId = dto.ChatId,
            AssignmentKey = assignmentKey,
            Title = title,
            Subject = subject,
            Description = description,
            DueDate = dueDate,
            Submitted = false,
            Attachment = string.Empty,
            ReviewStatus = string.Empty,
            ReviewComment = null,
            SubmittedAtUtc = null,
            CreatedAtUtc = now,
            MaterialFileName = materialFileName,
            MaterialStoredName = materialStoredName,
            MaterialSize = materialSize,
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

            var assignedAttachment = dto.Attachment?.Trim() ?? string.Empty;
            string? assignedFileToDelete = null;

            if (string.IsNullOrEmpty(assignedAttachment) && !string.IsNullOrEmpty(entity.AttachmentStoredName))
            {
                assignedFileToDelete = entity.AttachmentStoredName;
                entity.AttachmentStoredName = null;
                entity.AttachmentSize = null;
            }

            entity.Attachment = assignedAttachment;
            await db.SaveChangesAsync();
            await DeleteStoredFileIfUnusedAsync(db, assignedFileToDelete, entity.Id);

            return new UpdateTaskResponseDto(true, null, ToDto(entity));
        }

        entity.Title = title;
        entity.Subject = subject;
        entity.Description = description;
        entity.DueDate = NormalizeDate(dto.DueDate);
        var newAttachment = dto.Attachment?.Trim() ?? string.Empty;
        string? fileToDelete = null;

        if (string.IsNullOrEmpty(newAttachment) && !string.IsNullOrEmpty(entity.AttachmentStoredName))
        {
            fileToDelete = entity.AttachmentStoredName;
            entity.AttachmentStoredName = null;
            entity.AttachmentSize = null;
        }

        entity.Attachment = newAttachment;
        await db.SaveChangesAsync();
        await DeleteStoredFileIfUnusedAsync(db, fileToDelete, entity.Id);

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

       var oldStored = entity.AttachmentStoredName;
        var oldMaterialStored = entity.MaterialStoredName;
        db.Tasks.Remove(entity);
        await db.SaveChangesAsync();
        await DeleteStoredFileIfUnusedAsync(db, oldStored, entity.Id);
        await DeleteStoredFileIfUnusedAsync(db, oldMaterialStored, entity.Id);

        return new DeleteTaskResponseDto(true, null, dto.TaskId);
    }

    public async Task<SubmitTaskResponseDto> SubmitTaskAsync(int userId, SubmitTaskRequestDto dto)
    {
        await using var db = new AppDbContext();

        var entity = await db.Tasks.FirstOrDefaultAsync(t => t.Id == dto.TaskId && t.UserId == userId);
        if (entity is null)
            return new SubmitTaskResponseDto(false, "Task not found.", null);

        bool isAssignedTask = entity.CreatedByUserId is not null && entity.CreatedByUserId != entity.UserId;
        entity.Submitted = true;
        entity.ReviewStatus = isAssignedTask ? "Pending" : string.Empty;
        entity.ReviewComment = null;
        entity.SubmittedAtUtc = DateTime.UtcNow;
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
        t.CreatedByUserId is not null && t.CreatedByUserId != t.UserId,
        t.ReviewStatus,
        t.ReviewComment,
        t.MaterialFileName);

    private static string? ValidateUploadedFile(
    string? rawName,
    string? base64Data,
    out string fileName,
    out byte[] fileBytes)
    {
        fileName = Path.GetFileName(rawName?.Trim() ?? string.Empty);
        fileBytes = Array.Empty<byte>();

        if (string.IsNullOrWhiteSpace(fileName))
            return "File name is required.";
        if (string.IsNullOrWhiteSpace(base64Data))
            return "File data is empty.";

        try
        {
            fileBytes = Convert.FromBase64String(base64Data);
        }
        catch
        {
            return "Corrupted file data.";
        }

        if (fileBytes.Length == 0)
            return "File is empty.";
        if (fileBytes.Length > MaxFileSizeBytes)
            return "File size cannot exceed 10 MB.";

        return null;
    }

    private static async Task<string> SaveUploadedFileAsync(string fileName, byte[] fileBytes)
    {
        var uploadsDir = Path.Combine(AppContext.BaseDirectory, "uploads");
        Directory.CreateDirectory(uploadsDir);

        var storedName = $"{Guid.NewGuid():N}_{fileName}";
        var fullPath = Path.Combine(uploadsDir, storedName);
        await File.WriteAllBytesAsync(fullPath, fileBytes);
        return storedName;
    }

    public async Task<UploadTaskFileResponseDto> UploadTaskFileAsync(int userId, UploadTaskFileRequestDto dto)
    {
        var rawFileName = Path.GetFileName(dto.FileName?.Trim() ?? string.Empty);
        if (string.IsNullOrWhiteSpace(rawFileName))
            return new UploadTaskFileResponseDto(false, "File name is required.");

        if (string.IsNullOrWhiteSpace(dto.Base64Data))
            return new UploadTaskFileResponseDto(false, "File data is empty.");

        byte[] fileBytes;
        try
        {
            fileBytes = Convert.FromBase64String(dto.Base64Data);
        }
        catch
        {
            return new UploadTaskFileResponseDto(false, "Corrupted file data.");
        }

        if (fileBytes.Length == 0)
            return new UploadTaskFileResponseDto(false, "File is empty.");

        if (fileBytes.Length > MaxFileSizeBytes)
            return new UploadTaskFileResponseDto(false, "File size cannot exceed 10 MB.");

        await using var db = new AppDbContext();
        var entity = await db.Tasks.FirstOrDefaultAsync(t => t.Id == dto.TaskId && t.UserId == userId);
        if (entity is null)
            return new UploadTaskFileResponseDto(false, "Task not found.");

        if (entity.Submitted)
            return new UploadTaskFileResponseDto(false, "Cannot modify attachment of a submitted task.");

        var uploadsDir = Path.Combine(AppContext.BaseDirectory, "uploads");
        Directory.CreateDirectory(uploadsDir);

        var storedName = $"{Guid.NewGuid():N}_{rawFileName}";
        var fullPath = Path.Combine(uploadsDir, storedName);
        await File.WriteAllBytesAsync(fullPath, fileBytes);

        var oldStoredName = entity.AttachmentStoredName;

        entity.Attachment = rawFileName;
        entity.AttachmentStoredName = storedName;
        entity.AttachmentSize = fileBytes.Length;

        await db.SaveChangesAsync();

        await DeleteStoredFileIfUnusedAsync(db, oldStoredName, entity.Id);

        return new UploadTaskFileResponseDto(true, null, ToDto(entity));
    }

    public async Task<DownloadTaskFileResponseDto> DownloadTaskFileAsync(int userId, DownloadTaskFileRequestDto dto)
    {
        await using var db = new AppDbContext();
        var entity = await db.Tasks.FirstOrDefaultAsync(t => t.Id == dto.TaskId);
        if (entity is null)
            return new DownloadTaskFileResponseDto(false, "Task not found or access denied.");

        bool hasAccess = entity.UserId == userId || entity.CreatedByUserId == userId;
        if (!hasAccess && entity.ChatId is int taskChatId)
        {
            var member = await db.ChatMembers
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.ChatId == taskChatId && m.UserId == userId);

            hasAccess = member is not null &&
                string.Equals(member.Role, "Admin", StringComparison.OrdinalIgnoreCase);
        }

        if (!hasAccess)
            return new DownloadTaskFileResponseDto(false, "Task not found or access denied.");

        if (dto.IsMaterial)
        {
            if (string.IsNullOrWhiteSpace(entity.MaterialStoredName))
                return new DownloadTaskFileResponseDto(false, "Material file not found.");

            var materialPath = Path.Combine(AppContext.BaseDirectory, "uploads", entity.MaterialStoredName);
            if (!File.Exists(materialPath))
                return new DownloadTaskFileResponseDto(false, "Material file no longer exists on the server.");

            var materialBytes = await File.ReadAllBytesAsync(materialPath);
            return new DownloadTaskFileResponseDto(
                true,
                null,
                string.IsNullOrWhiteSpace(entity.MaterialFileName) ? entity.MaterialStoredName : entity.MaterialFileName,
                Convert.ToBase64String(materialBytes));
        }

        if (entity.UserId != userId && !entity.Submitted)
            return new DownloadTaskFileResponseDto(false, "Student has not submitted this task yet.");   

        if (string.IsNullOrWhiteSpace(entity.AttachmentStoredName))
            return new DownloadTaskFileResponseDto(false, "File not found.");

        var fullPath = Path.Combine(AppContext.BaseDirectory, "uploads", entity.AttachmentStoredName);
        if (!File.Exists(fullPath))
            return new DownloadTaskFileResponseDto(false, "File no longer exists on the server.");

        var fileBytes = await File.ReadAllBytesAsync(fullPath);
        return new DownloadTaskFileResponseDto(
            true,
            null,
            string.IsNullOrWhiteSpace(entity.Attachment) ? entity.AttachmentStoredName : entity.Attachment,
            Convert.ToBase64String(fileBytes));
    }

    private static async Task DeleteStoredFileIfUnusedAsync(AppDbContext db, string? storedName, int excludeTaskId)
    {
        if (string.IsNullOrWhiteSpace(storedName))
            return;

        bool stillUsed = await db.Tasks.AnyAsync(t =>
            t.Id != excludeTaskId &&
            (t.AttachmentStoredName == storedName || t.MaterialStoredName == storedName));

        if (stillUsed)
            return;

        var fullPath = Path.Combine(AppContext.BaseDirectory, "uploads", storedName);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
    }

    public async Task<GetAssignedTasksResponseDto> GetAssignedTasksAsync(int userId)
    {
        await using var db = new AppDbContext();

        var memberships = await db.ChatMembers
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .Select(m => new { m.ChatId, m.Role })
            .ToListAsync();

        var adminChatIds = memberships
            .Where(m => string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.ChatId)
            .ToHashSet();

        if (adminChatIds.Count == 0)
            return new GetAssignedTasksResponseDto(true, null, false, new List<AssignedTaskGroupDto>());

        var rawTasks = await db.Tasks
            .AsNoTracking()
            .Include(t => t.User)
            .Where(t =>
                (t.ChatId != null && adminChatIds.Contains(t.ChatId.Value) &&
                 t.CreatedByUserId != null && t.UserId != t.CreatedByUserId) ||
                (t.ChatId == null && t.CreatedByUserId == userId && t.UserId != userId))
            .OrderByDescending(t => t.CreatedAtUtc)
            .ThenBy(t => t.Id)
            .ToListAsync();

        var chatIds = rawTasks
            .Where(t => t.ChatId.HasValue)
            .Select(t => t.ChatId!.Value)
            .Distinct()
            .ToList();

        var chatNames = chatIds.Count == 0
            ? new Dictionary<int, string>()
            : await db.Chats
                .AsNoTracking()
                .Where(c => chatIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Title ?? string.Empty);

        static string GetGroupKey(UserTask t) =>
            !string.IsNullOrWhiteSpace(t.AssignmentKey)
                ? t.AssignmentKey
                : $"legacy:{t.CreatedByUserId}:{t.Title}:{t.Subject}:{t.DueDate:yyyyMMdd}:{t.CreatedAtUtc:yyyyMMddHHmmss}";

        var groups = rawTasks
            .GroupBy(GetGroupKey)
            .Select(g =>
            {
                var first = g.First();
                var groupName = first.ChatId is int cid && chatNames.TryGetValue(cid, out var cn)
                    ? cn
                    : first.Subject;

                var submissions = g
                    .Select(ToSubmissionDto)
                    .OrderByDescending(s => s.Submitted)
                    .ThenBy(s => s.ReviewStatus == "Pending" ? 0 : s.ReviewStatus == "Returned" ? 1 : s.ReviewStatus == "Accepted" ? 2 : 3)
                    .ThenBy(s => s.StudentName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                return new AssignedTaskGroupDto(
                    g.Key,
                    first.ChatId,
                    groupName,
                    first.Title,
                    first.Subject,
                    first.Description,
                    NormalizeDate(first.DueDate),
                    first.CreatedAtUtc,
                    submissions.Count,
                    submissions.Count(s => s.Submitted),
                    submissions.Count(s => string.Equals(s.ReviewStatus, "Accepted", StringComparison.OrdinalIgnoreCase)),
                    submissions.Count(s => string.Equals(s.ReviewStatus, "Returned", StringComparison.OrdinalIgnoreCase)),
                    submissions,
                    first.MaterialFileName
                    );
            })
            .OrderByDescending(g => g.CreatedAtUtc)
            .ToList();

        bool canManage = adminChatIds.Count > 0 || groups.Count > 0;
        return new GetAssignedTasksResponseDto(true, null, canManage, groups);
    }

    public async Task<ReviewTaskResponseDto> ReviewTaskAsync(int reviewerUserId, ReviewTaskRequestDto dto)
    {
        await using var db = new AppDbContext();

        var entity = await db.Tasks
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.Id == dto.TaskId);

        if (entity is null)
            return new ReviewTaskResponseDto(false, "Task not found.");

        bool canReview = entity.CreatedByUserId == reviewerUserId;
        if (!canReview && entity.ChatId is int taskChatId)
        {
            var member = await db.ChatMembers
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.ChatId == taskChatId && m.UserId == reviewerUserId);

            canReview = member is not null &&
                string.Equals(member.Role, "Admin", StringComparison.OrdinalIgnoreCase);
        }

        if (!canReview)
            return new ReviewTaskResponseDto(false, "Only the task creator or group admin can review this task.");

        if (!entity.Submitted)
            return new ReviewTaskResponseDto(false, "Student has not submitted this task yet.");

        var comment = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment.Trim();
        if (comment is not null && comment.Length > 500)
            return new ReviewTaskResponseDto(false, "Comment is too long (max 500 characters).");

        if (dto.Accept)
        {
            entity.Submitted = true;
            entity.ReviewStatus = "Accepted";
            entity.ReviewComment = comment;
        }
        else
        {
            entity.Submitted = false;
            entity.ReviewStatus = "Returned";
            entity.ReviewComment = comment;
        }

        await db.SaveChangesAsync();
        return new ReviewTaskResponseDto(true, null, ToSubmissionDto(entity));
    }

    private static AssignedSubmissionDto ToSubmissionDto(UserTask t) => new(
        t.Id,
        t.UserId,
        string.IsNullOrWhiteSpace(t.User?.Username) ? $"User #{t.UserId}" : t.User.Username,
        t.Submitted,
        t.ReviewStatus,
        t.ReviewComment,
        t.Submitted ? t.Attachment : string.Empty,
        t.SubmittedAtUtc);

    public async Task<List<int>> GetChatMemberIdsAsync(int chatId)
    {
        await using var db = new AppDbContext();
        return await db.ChatMembers
            .AsNoTracking()
            .Where(m => m.ChatId == chatId)
            .Select(m => m.UserId)
            .Distinct()
            .ToListAsync();
    }

    public async Task<List<int>> GetTaskWatcherUserIdsAsync(int taskId, int excludeUserId)
    {
        await using var db = new AppDbContext();

        var task = await db.Tasks
            .AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => new { t.UserId, t.CreatedByUserId, t.ChatId })
            .FirstOrDefaultAsync();

        if (task is null)
            return new List<int>();

        var userIds = new HashSet<int> { task.UserId };
        if (task.CreatedByUserId is int creatorId)
            userIds.Add(creatorId);

        if (task.ChatId is int chatId)
        {
            var members = await db.ChatMembers
                .AsNoTracking()
                .Where(m => m.ChatId == chatId)
                .Select(m => new { m.UserId, m.Role })
                .ToListAsync();

            foreach (var m in members)
            {
                if (string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase))
                    userIds.Add(m.UserId);
            }
        }

        userIds.Remove(excludeUserId);
        return userIds.ToList();
    }

    public async Task<(DeleteAssignedTaskResponseDto Response, List<int> NotifyUserIds)> DeleteAssignedTaskAsync(
        int userId,
        DeleteAssignedTaskRequestDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.AssignmentKey))
            return (new DeleteAssignedTaskResponseDto(false, "Invalid assignment key."), new List<int>());

        await using var db = new AppDbContext();

        var memberships = await db.ChatMembers
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .ToListAsync();

        var adminChatIds = memberships
            .Where(m => string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.ChatId)
            .ToHashSet();

        if (adminChatIds.Count == 0)
            return (new DeleteAssignedTaskResponseDto(false, "Access denied."), new List<int>());

        var candidateTasks = await db.Tasks
            .Where(t =>
                (t.ChatId.HasValue && adminChatIds.Contains(t.ChatId.Value)
                    && t.CreatedByUserId != null && t.UserId != t.CreatedByUserId)
                || (t.CreatedByUserId == userId && t.UserId != userId))
            .ToListAsync();

        static string GetGroupKey(UserTask t) =>
            !string.IsNullOrWhiteSpace(t.AssignmentKey)
                ? t.AssignmentKey
                : $"legacy:{t.ChatId}:{t.CreatedByUserId}:{t.Title}:{t.Subject}:{t.DueDate:yyyyMMdd}:{t.CreatedAtUtc:yyyyMMddHHmmss}";

        var key = dto.AssignmentKey.Trim();
        var matchingTasks = candidateTasks
            .Where(t => string.Equals(GetGroupKey(t), key, StringComparison.Ordinal))
            .ToList();

        if (matchingTasks.Count == 0)
            return (new DeleteAssignedTaskResponseDto(false, "Assigned task not found or access denied."), new List<int>());

        var notifyUserIds = new HashSet<int>();
        var chatIds = new HashSet<int>();
        var storedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in matchingTasks)
        {
            notifyUserIds.Add(t.UserId);
            if (t.CreatedByUserId is int creatorId)
                notifyUserIds.Add(creatorId);
            if (t.ChatId is int cid)
                chatIds.Add(cid);
            if (!string.IsNullOrWhiteSpace(t.AttachmentStoredName))
                storedFiles.Add(t.AttachmentStoredName);
            if (!string.IsNullOrWhiteSpace(t.MaterialStoredName))
                storedFiles.Add(t.MaterialStoredName);
        }

        if (chatIds.Count > 0)
        {
            var chatMembers = await db.ChatMembers
                .AsNoTracking()
                .Where(m => chatIds.Contains(m.ChatId))
                .Select(m => new { m.UserId, m.Role })
                .ToListAsync();

            foreach (var m in chatMembers)
            {
                if (string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase))
                    notifyUserIds.Add(m.UserId);
            }
        }

        notifyUserIds.Remove(userId);

        db.Tasks.RemoveRange(matchingTasks);
        await db.SaveChangesAsync();

        foreach (var storedName in storedFiles)
        {
            await DeleteStoredFileIfUnusedAsync(db, storedName, 0);
        }

        return (new DeleteAssignedTaskResponseDto(true, null, matchingTasks.Count), notifyUserIds.ToList());
    }

    public async Task<(UpdateAssignedTaskResponseDto Response, List<int> NotifyUserIds)> UpdateAssignedTaskAsync(
        int userId,
        UpdateAssignedTaskRequestDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.AssignmentKey))
            return (new UpdateAssignedTaskResponseDto(false, "Invalid assignment key."), new List<int>());

        var error = Validate(dto.Title, dto.Subject, dto.Description, out var title, out var subject, out var description);
        if (error is not null)
            return (new UpdateAssignedTaskResponseDto(false, error), new List<int>());

        await using var db = new AppDbContext();

        var memberships = await db.ChatMembers
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .ToListAsync();

        var adminChatIds = memberships
            .Where(m => string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.ChatId)
            .ToHashSet();

        if (adminChatIds.Count == 0)
            return (new UpdateAssignedTaskResponseDto(false, "Access denied."), new List<int>());

        var candidateTasks = await db.Tasks
            .Where(t =>
                (t.ChatId.HasValue && adminChatIds.Contains(t.ChatId.Value)
                    && t.CreatedByUserId != null && t.UserId != t.CreatedByUserId)
                || (t.CreatedByUserId == userId && t.UserId != userId))
            .ToListAsync();

        static string GetGroupKey(UserTask t) =>
            !string.IsNullOrWhiteSpace(t.AssignmentKey)
                ? t.AssignmentKey
                : $"legacy:{t.ChatId}:{t.CreatedByUserId}:{t.Title}:{t.Subject}:{t.DueDate:yyyyMMdd}:{t.CreatedAtUtc:yyyyMMddHHmmss}";

        var key = dto.AssignmentKey.Trim();
        var matchingTasks = candidateTasks
            .Where(t => string.Equals(GetGroupKey(t), key, StringComparison.Ordinal))
            .ToList();

        if (matchingTasks.Count == 0)
            return (new UpdateAssignedTaskResponseDto(false, "Assigned task not found or access denied."), new List<int>());

        var firstChatId = matchingTasks.FirstOrDefault(t => t.ChatId.HasValue)?.ChatId;
        if (string.IsNullOrWhiteSpace(subject) && firstChatId is int chatId)
        {
            var chatTitle = await db.Chats
                .AsNoTracking()
                .Where(c => c.Id == chatId)
                .Select(c => c.Title)
                .FirstOrDefaultAsync();

            if (!string.IsNullOrWhiteSpace(chatTitle))
            {
                subject = chatTitle.Trim();
                if (subject.Length > MaxSubjectLength)
                    subject = subject[..MaxSubjectLength];
            }
        }

        var dueDate = NormalizeDate(dto.DueDate);

        string? newMaterialFileName = null;
        string? newMaterialStoredName = null;
        long? newMaterialSize = null;
        bool replaceMaterial = !string.IsNullOrWhiteSpace(dto.MaterialBase64);

        if (replaceMaterial)
        {
            var fileError = ValidateUploadedFile(
                dto.MaterialFileName,
                dto.MaterialBase64,
                out var parsedName,
                out var fileBytes);
            if (fileError is not null)
                return (new UpdateAssignedTaskResponseDto(false, fileError), new List<int>());

            newMaterialFileName = parsedName;
            newMaterialStoredName = await SaveUploadedFileAsync(parsedName, fileBytes);
            newMaterialSize = fileBytes.Length;
        }

        var oldMaterialFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var legacyNewKey = matchingTasks.Any(t => string.IsNullOrWhiteSpace(t.AssignmentKey))
            ? Guid.NewGuid().ToString("N")
            : null;

        var notifyUserIds = new HashSet<int>();
        var chatIds = new HashSet<int>();

        foreach (var t in matchingTasks)
        {
            t.Title = title;
            t.Subject = subject;
            t.Description = description;
            t.DueDate = dueDate;

            if (replaceMaterial)
            {
                if (!string.IsNullOrWhiteSpace(t.MaterialStoredName))
                    oldMaterialFiles.Add(t.MaterialStoredName);

                t.MaterialFileName = newMaterialFileName!;
                t.MaterialStoredName = newMaterialStoredName;
                t.MaterialSize = newMaterialSize;
            }
            else if (dto.RemoveMaterial)
            {
                if (!string.IsNullOrWhiteSpace(t.MaterialStoredName))
                    oldMaterialFiles.Add(t.MaterialStoredName);

                t.MaterialFileName = string.Empty;
                t.MaterialStoredName = null;
                t.MaterialSize = null;
            }

            if (legacyNewKey is not null && string.IsNullOrWhiteSpace(t.AssignmentKey))
                t.AssignmentKey = legacyNewKey;

            notifyUserIds.Add(t.UserId);
            if (t.CreatedByUserId is int creatorId)
                notifyUserIds.Add(creatorId);
            if (t.ChatId is int cid)
                chatIds.Add(cid);
        }

        if (chatIds.Count > 0)
        {
            var chatMembers = await db.ChatMembers
                .AsNoTracking()
                .Where(m => chatIds.Contains(m.ChatId))
                .ToListAsync();

            foreach (var m in chatMembers)
            {
                if (string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase))
                    notifyUserIds.Add(m.UserId);
            }
        }

        await db.SaveChangesAsync();
        foreach (var oldFile in oldMaterialFiles)
        {
            await DeleteStoredFileIfUnusedAsync(db, oldFile, 0);
        }

        return (new UpdateAssignedTaskResponseDto(true, null, matchingTasks.Count), notifyUserIds.ToList());
    }
}