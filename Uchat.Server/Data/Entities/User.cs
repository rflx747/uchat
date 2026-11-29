namespace Uchat.Server.Data.Entities;

// Таблица пользователей мессенджера
public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty; // Уникальный логин
    public string PasswordHash { get; set; } = string.Empty; // Хеш пароля (думаю на BCrypt сделать делается легко), чтобы не хранить пароли юзеров в БД в открытом виде 
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; // Дата и время регистрации

    // Навигационные свойства: в каких чатах состоит и какие сообщения отправил
    public ICollection<ChatMember> ChatMemberships { get; set; } = [];
    public ICollection<Message> Messages { get; set; } = [];
}