namespace Uchat.Server.Data.Entities;

public class UserContact
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int ContactUserId { get; set; }
    public User ContactUser { get; set; } = null!;

    public DateTime AddedAtUtc { get; set; } = DateTime.UtcNow;
}