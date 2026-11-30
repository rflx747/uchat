namespace Uchat.Server.Data.Entities;

public class ChatMember
{
    public int ChatId { get; set; } 
    public Chat Chat { get; set; } = null!;

    public int UserId { get; set; } 
    public User User { get; set; } = null!;

    public DateTime JoinedAtUtc { get; set; } = DateTime.UtcNow; 
}