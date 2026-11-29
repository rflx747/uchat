namespace Uchat.Shared.Contracts;

public record ChatDto(int Id, string Title, bool IsGroup, bool IsStudyGroup);

public record CreateGroupRequestDto(string Title, bool IsStudyGroup);

public record CreateGroupResponseDto(bool Success, string? Error = null, ChatDto? Chat = null);

public record GetChatsRequestDto();

public record GetChatsResponseDto(bool Success, string? Error = null, List<ChatDto>? Chats = null);