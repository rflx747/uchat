using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public class EventService
{
    private const int MaxTitleLength = 100;
    private const int MaxDescriptionLength = 1000;
    private static readonly TimeSpan MaxEventLength = TimeSpan.FromDays(7);
    private static readonly TimeSpan MaxQueryRange = TimeSpan.FromDays(62);

    public async Task<CreateEventResponseDto> CreateAsync(int userId, CreateEventRequestDto dto)
    {
        var title = dto.Title?.Trim() ?? string.Empty;
        var description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();

        if (title.Length == 0)
            return new CreateEventResponseDto(false, "Enter an event title.");
        if (title.Length > MaxTitleLength)
            return new CreateEventResponseDto(false, $"Title is too long (max {MaxTitleLength} characters).");
        if (description?.Length > MaxDescriptionLength)
            return new CreateEventResponseDto(false, $"Description is too long (max {MaxDescriptionLength} characters).");

        var start = AsUtc(dto.StartUtc);
        var end = AsUtc(dto.EndUtc);

        if (end <= start)
            return new CreateEventResponseDto(false, "Event must end after it starts.");
        if (end - start > MaxEventLength)
            return new CreateEventResponseDto(false, "Event can't be longer than 7 days.");

        await using var db = new AppDbContext();

        string? chatTitle = null;
        if (dto.ChatId is int chatId)
        {
            var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == chatId);
            if (chat is null || !chat.IsGroup)
                return new CreateEventResponseDto(false, "Group not found.");

            bool isMember = await db.ChatMembers.AnyAsync(m => m.ChatId == chatId && m.UserId == userId);
            if (!isMember)
                return new CreateEventResponseDto(false, "You are not a member of this group.");

            chatTitle = chat.Title;
        }

        var calendarEvent = new CalendarEvent
        {
            UserId = userId,
            ChatId = dto.ChatId,
            Title = title,
            Description = description,
            StartUtc = start,
            EndUtc = end
        };

        db.CalendarEvents.Add(calendarEvent);
        await db.SaveChangesAsync();

        string creatorName = await db.Users
            .Where(u => u.Id == userId)
            .Select(u => u.Username)
            .FirstAsync();

        return new CreateEventResponseDto(true, null, new EventDto(
            calendarEvent.Id, title, description, start, end,
            calendarEvent.ChatId, chatTitle, creatorName, true));
    }

    public async Task<GetEventsResponseDto> GetAsync(int userId, GetEventsRequestDto dto)
    {
        var from = AsUtc(dto.FromUtc);
        var to = AsUtc(dto.ToUtc);

        if (to <= from || to - from > MaxQueryRange)
            return new GetEventsResponseDto(false, "Invalid date range.");

        await using var db = new AppDbContext();

        var rows = await db.CalendarEvents
            .Where(e => e.EndUtc > from && e.StartUtc < to
                        && ((e.ChatId == null && e.UserId == userId)
                            || (e.ChatId != null
                                && db.ChatMembers.Any(m => m.ChatId == e.ChatId && m.UserId == userId))))
            .OrderBy(e => e.StartUtc)
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.Description,
                e.StartUtc,
                e.EndUtc,
                e.ChatId,
                ChatTitle = e.Chat != null ? e.Chat.Title : null,
                CreatorName = e.User.Username,
                e.UserId
            })
            .ToListAsync();

        var events = rows
            .Select(r => new EventDto(
                r.Id, r.Title, r.Description, AsUtc(r.StartUtc), AsUtc(r.EndUtc),
                r.ChatId, r.ChatTitle, r.CreatorName, r.UserId == userId))
            .ToList();

        return new GetEventsResponseDto(true, null, events);
    }

    public async Task<DeleteEventResponseDto> DeleteAsync(int userId, DeleteEventRequestDto dto)
    {
        await using var db = new AppDbContext();

        var calendarEvent = await db.CalendarEvents
            .FirstOrDefaultAsync(e => e.Id == dto.Id && e.UserId == userId);

        if (calendarEvent is null)
            return new DeleteEventResponseDto(false, "Event not found.");

        db.CalendarEvents.Remove(calendarEvent);
        await db.SaveChangesAsync();

        return new DeleteEventResponseDto(true, null, dto.Id);
    }

    public async Task<GetMyGroupsResponseDto> GetMyGroupsAsync(int userId)
    {
        await using var db = new AppDbContext();

        var groups = await db.ChatMembers
            .Where(m => m.UserId == userId && m.Chat.IsGroup)
            .Select(m => new GroupInfoDto(m.ChatId, m.Chat.Title ?? "Group"))
            .ToListAsync();

        groups = groups.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

        return new GetMyGroupsResponseDto(true, null, groups);
    }
    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
