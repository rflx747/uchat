namespace Uchat.Server.Data.Entities;

// Таблица сообщений
public class Message
{
    public int Id { get; set; } 

    public int ChatId { get; set; } // В какой чат отправлено сообщение
    public Chat Chat { get; set; } = null!; 

    public int SenderId { get; set; }  // Кто отправил сообщение
    public User Sender { get; set; } = null!;

    public string Content { get; set; } = string.Empty;  // Сам текст сообщения
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow; // Время отправки
    public DateTime? EditedAtUtc { get; set; } // Время последнего редактирования (null, если не менялось)
    public bool IsDeleted { get; set; } // true - сообщение удалено (запись остаётся в БД, но скрывается в чате)
}