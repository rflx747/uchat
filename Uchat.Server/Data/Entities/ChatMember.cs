namespace Uchat.Server.Data.Entities;

public class ChatMember
{
    public int ChatId { get; set; } 
    public Chat Chat { get; set; } = null!;

    public int UserId { get; set; } 
    public User User { get; set; } = null!;
    public string Role { get; set; } = "Member";

    public DateTime JoinedAtUtc { get; set; } = DateTime.UtcNow; 

    public bool IsPinned { get; set; }
    public DateTime? PinnedAtUtc { get; set; }
    public bool IsMuted { get; set; }
    public int LastReadMessageId { get; set; }
}