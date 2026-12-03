namespace Uchat.Shared.Contracts;

public sealed record EventDto(
    int Id,
    string Title,
    string? Description,
    DateTime StartUtc,
    DateTime EndUtc,
    int? ChatId,
    string? ChatTitle,
    string CreatorName,
    bool IsMine);

public sealed record CreateEventRequestDto(string Title, string? Description, DateTime StartUtc, DateTime EndUtc, int? ChatId = null);

public sealed record CreateEventResponseDto(bool Success, string? ErrorMessage = null, EventDto? Event = null);

public sealed record GetEventsRequestDto(DateTime FromUtc, DateTime ToUtc);

public sealed record GetEventsResponseDto(bool Success, string? ErrorMessage = null, List<EventDto>? Events = null);

public sealed record DeleteEventRequestDto(int Id);

public sealed record DeleteEventResponseDto(bool Success, string? ErrorMessage = null, int Id = 0);

public sealed record GetMyGroupsRequestDto();

public sealed record GroupInfoDto(int ChatId, string Title);

public sealed record GetMyGroupsResponseDto(bool Success, string? ErrorMessage = null, List<GroupInfoDto>? Groups = null);
