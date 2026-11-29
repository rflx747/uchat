namespace Uchat.Server.Data.Entities;

// Таблица чатов (подходит и для лички, и для групповых чатов)
public class Chat
{
    public int Id { get; set; }
    public string? Title { get; set; }  // Название группы (для личных чатов остаётся null)
    public bool IsGroup { get; set; } // true - групповой чат, false - личный диалог
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; // Дата создания чата

    // Связи: участники чата и вся его история сообщений
    public ICollection<ChatMember> Members { get; set; } = [];
    public ICollection<Message> Messages { get; set; } = [];
}