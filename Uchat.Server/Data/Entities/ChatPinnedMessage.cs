namespace Uchat.Server.Data.Entities;

public class ChatPinnedMessage
{
    public int ChatId { get; set; }
    public Chat Chat { get; set; } = null!;

    public int MessageId { get; set; }
    public Message Message { get; set; } = null!;

    public int PinnedByUserId { get; set; }
    public DateTime PinnedAtUtc { get; set; } = DateTime.UtcNow;
}