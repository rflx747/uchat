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

    public UserStatus Status { get; set; } = UserStatus.Online;

    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string University { get; set; } = string.Empty;
    public string StudyGroup { get; set; } = string.Empty;
    public OnlineVisibility OnlineVisibility { get; set; } = OnlineVisibility.Everyone;
    public bool AllowSearchByUsername { get; set; } = true;

    public ICollection<ChatMember> ChatMemberships { get; set; } = [];
    public ICollection<Message> Messages { get; set; } = [];
}