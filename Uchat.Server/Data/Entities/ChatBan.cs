namespace Uchat.Server.Data.Entities;

public class ChatBan
{
    public int ChatId { get; set; }
    public Chat Chat { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public DateTime BannedAtUtc { get; set; } = DateTime.UtcNow;
}