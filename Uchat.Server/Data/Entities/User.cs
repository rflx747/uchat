using Uchat.Shared.Contracts;

namespace Uchat.Server.Data.Entities;

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public byte[]? AvatarData { get; set; }
    public int AvatarVersion { get; set; }

    public OnlineVisibility OnlineVisibility { get; set; } = OnlineVisibility.Everyone;
    public bool AllowSearchByUsername { get; set; } = true;

    public ICollection<ChatMember> ChatMemberships { get; set; } = [];
    public ICollection<Message> Messages { get; set; } = [];
}