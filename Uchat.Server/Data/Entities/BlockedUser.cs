namespace Uchat.Server.Data.Entities;

public class BlockedUser
{
    public int Id { get; set; }

    public int BlockerUserId { get; set; }
    public User BlockerUser { get; set; } = null!;

    public int BlockedUserId { get; set; }
    public User Blocked { get; set; } = null!;

    public DateTime BlockedAtUtc { get; set; } = DateTime.UtcNow;
}