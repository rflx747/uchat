namespace Uchat.Server.Data.Entities;

// Промежуточная таблица, которая связывает пользователей и чаты (many to many)
public class ChatMember
{
    public int ChatId { get; set; } // ID чата
    public Chat Chat { get; set; } = null!;

    public int UserId { get; set; } // ID участника
    public User User { get; set; } = null!;

    public DateTime JoinedAtUtc { get; set; } = DateTime.UtcNow; // Когда пользователь попал в чат
}