namespace Uchat.Server.Data.Entities;

public class Message
{
    public int Id { get; set; } 

    public int ChatId { get; set; } 
    public Chat Chat { get; set; } = null!; 

    public int SenderId { get; set; }  
    public User Sender { get; set; } = null!;

    public string Content { get; set; } = string.Empty;  
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow; 
    public DateTime? EditedAtUtc { get; set; } 
    public bool IsDeleted { get; set; }
    public string? AttachmentName { get; set; }
    public string? AttachmentStoredName { get; set; }
    public long? AttachmentSize { get; set; }
    public bool IsMedia { get; set; }
    public int? ReplyToMessageId { get; set; }
    public Message? ReplyToMessage { get; set; }
    public string? ForwardedFromSender { get; set; }

    public int? ThreadRootMessageId { get; set; }
    public Message? ThreadRootMessage { get; set; }
}