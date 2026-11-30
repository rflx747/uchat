namespace Uchat.Shared.Contracts;

// Клиент -> сервер: создать личный чат с пользователем с таким логином
public sealed record CreateChatRequestDto(string Username);

// Сервер -> клиенты: чат создан (получают оба участника)
public sealed record ChatCreatedDto(int ChatId);

// Клиент -> сервер: отправить сообщение в чат
public sealed record SendMessageRequestDto(int ChatId, string Text);

// Сервер -> клиенты: новое сообщение в чате (получают все участники чата)
public sealed record NewMessageDto(int ChatId, string Sender, string Text, DateTime SentAt);
