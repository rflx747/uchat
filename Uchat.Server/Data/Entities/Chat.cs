namespace Uchat.Server.Data.Entities;

public class Chat
{
    public int Id { get; set; }
    public string? Title { get; set; }  
    public bool IsGroup { get; set; } 
    public bool IsStudyGroup { get; set; }
    public bool IsChannel { get; set; }
    public bool CommentsEnabled { get; set; } = true;
    public bool IsPublic { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; 
    public int? PinnedMessageId { get; set; }
    public ICollection<ChatMember> Members { get; set; } = [];
    public ICollection<Message> Messages { get; set; } = [];
}