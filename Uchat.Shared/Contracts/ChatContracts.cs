namespace Uchat.Shared.Contracts;

public sealed record ChatDto(int Id, string Title, bool IsGroup, bool IsStudyGroup, bool IsPinned = false, DateTime? PinnedAtUtc = null, bool IsMuted = false);

public sealed record CreateGroupRequestDto(string Title, bool IsStudyGroup);

public sealed record CreateGroupResponseDto(bool Success, string? Error = null, ChatDto? Chat = null);

public sealed record GetChatsRequestDto();

public sealed record GetChatsResponseDto(bool Success, string? Error = null, List<ChatDto>? Chats = null);
// Клиент -> сервер: создать личный чат с пользователем с таким логином
public sealed record CreateChatRequestDto(string Username);

// Сервер -> клиенту: чат создан (получают оба участника, каждому со своим Title)
public sealed record ChatCreatedDto(
    int ChatId,
    string? Title = null,
    bool IsGroup = false,
    bool IsStudyGroup = false);

// Клиент -> сервер: отправить сообщение в чат
public sealed record SendMessageRequestDto(int ChatId, string Text);

// Сервер -> клиенты: новое сообщение в чате (получают все участники чата)
public sealed record NewMessageDto(int ChatId, string Sender, string Text, DateTime SentAt);
public sealed record GetMessagesRequestDto(int ChatId);
public sealed record GetMessagesResponseDto(bool Success, string? Error = null, int ChatId = 0, List<NewMessageDto>? Messages = null);

public sealed record GroupMemberDto(int UserId, string Username, DateTime JoinedAtUtc);

public sealed record AddGroupMemberRequestDto(int ChatId, string Username);

public sealed record AddGroupMemberResponseDto(
    bool Success,
    string? Error = null,
    GroupMemberDto? Member = null);

public sealed record GetGroupMembersRequestDto(int ChatId);

public sealed record GetGroupMembersResponseDto(
    bool Success,
    string? Error = null,
    List<GroupMemberDto>? Members = null);

public sealed record SetChatPinRequestDto(int ChatId, bool IsPinned);
public sealed record SetChatPinResponseDto(bool Success, string? Error = null, int ChatId = 0, bool IsPinned = false, DateTime? PinnedAtUtc = null);

public sealed record SetChatMuteRequestDto(int ChatId, bool IsMuted);
public sealed record SetChatMuteResponseDto(bool Success, string? Error = null, int ChatId = 0, bool IsMuted = false);

public sealed record RenameGroupRequestDto(int ChatId, string Title);
public sealed record RenameGroupResponseDto(bool Success, string? Error = null, int ChatId = 0, string? Title = null);
public sealed record GroupRenamedDto(int ChatId, string Title);

public sealed record DeleteChatRequestDto(int ChatId);
public sealed record DeleteChatResponseDto(bool Success, string? Error = null, int ChatId = 0);
public sealed record ChatDeletedDto(int ChatId);