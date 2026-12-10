namespace Uchat.Server.Data.Entities;

public class UserTask
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int? CreatedByUserId { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime DueDate { get; set; }
    public bool Submitted { get; set; }
    public string Attachment { get; set; } = string.Empty;
    public string? AttachmentStoredName { get; set; }
    public long? AttachmentSize { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public int? ChatId { get; set; }
    public string? AssignmentKey { get; set; }
    public string ReviewStatus { get; set; } = string.Empty;
    public string? ReviewComment { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }

    public string MaterialFileName { get; set; } = string.Empty;
    public string? MaterialStoredName { get; set; }
    public long? MaterialSize { get; set; }
}