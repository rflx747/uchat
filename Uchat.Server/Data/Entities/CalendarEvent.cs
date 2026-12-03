namespace Uchat.Server.Data.Entities;

public class CalendarEvent
{
    public int Id { get; set; }

    public int UserId { get; set; } 
    public User User { get; set; } = null!;

    public int? ChatId { get; set; }
    public Chat? Chat { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    public DateTime StartUtc { get; set; } 
    public DateTime EndUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
