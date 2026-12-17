namespace Uchat.Shared.Contracts;

public sealed record ChatDto(
    int Id,
    string Title,
    bool IsGroup,
    bool IsStudyGroup,
    bool IsPinned = false,
    DateTime? PinnedAtUtc = null,
    bool IsMuted = false,
    string Role = "Member",
    int? OtherUserId = null,
    bool IsOnline = false,
    int UnreadCount = 0,
    int AvatarVersion = 0,
    int OtherLastReadMessageId = 0,
    int? PinnedMessageId = null,
    string? PinnedMessageSender = null,
    string? PinnedMessagePreview = null,
    List<PinnedMessageDto>? PinnedMessages = null,
    UserStatus Status = UserStatus.Online,
    bool IsChannel = false,
    DateTime? LastMessageAtUtc = null,
    bool CommentsEnabled = true,
    bool IsPublic = true);

public sealed record MarkChatReadRequestDto(int ChatId, int LastReadMessageId);

public sealed record MarkChatReadResponseDto(bool Success, string? Error = null, int ChatId = 0, int LastReadMessageId = 0);

public sealed record ChatReadUpdatedDto(int ChatId, int ReaderUserId, int LastReadMessageId);

public sealed record CreateGroupRequestDto(string Title, bool IsStudyGroup, bool IsChannel = false, bool CommentsEnabled = true, bool IsPublic = true);

public sealed record CreateGroupResponseDto(bool Success, string? Error = null, ChatDto? Chat = null);

public sealed record GetChatsRequestDto();

public sealed record GetChatsResponseDto(bool Success, string? Error = null, List<ChatDto>? Chats = null);

public sealed record CreateChatRequestDto(string Username);

public sealed record ChatCreatedDto(
    int ChatId,
    string? Title = null,
    bool IsGroup = false,
    bool IsStudyGroup = false,
    string Role = "Member",
    int? OtherUserId = null,
    bool IsOnline = false,
    int AvatarVersion = 0,
    UserStatus Status = UserStatus.Online,
    bool IsChannel = false,
    bool CommentsEnabled = true,
    bool IsPublic = true);


public sealed record SendMessageRequestDto(int ChatId, string Text, int? ReplyToMessageId = null, int? ThreadRootMessageId = null);

public sealed record NewMessageDto(
    int ChatId,
    string Sender,
    string Text,
    DateTime SentAt,
    int MessageId = 0,
    DateTime? EditedAtUtc = null,
    bool IsDeleted = false,
    string? AttachmentName = null,
    long? AttachmentSize = null,
    bool IsMedia = false,
    int? ReplyToMessageId = null,
    string? ReplyToSender = null,
    string? ReplyToText = null,
    string? ForwardedFromSender = null,
    List<ReactionSummaryDto>? Reactions = null,
    int CommentCount = 0,
    int? ThreadRootMessageId = null);

public sealed record GetMessagesRequestDto(int ChatId, int? AfterMessageId = null, int? ThreadRootMessageId = null);
public sealed record GetMessagesResponseDto(bool Success, string? Error = null, int ChatId = 0, List<NewMessageDto>? Messages = null, int? ThreadRootMessageId = null);

public sealed record EditMessageRequestDto(int ChatId, int MessageId, string Text);
public sealed record EditMessageResponseDto(bool Success, string? Error = null, int ChatId = 0, int MessageId = 0, string? Text = null, DateTime? EditedAtUtc = null);
public sealed record MessageEditedDto(int ChatId, int MessageId, string Text, DateTime EditedAtUtc);

public sealed record DeleteMessageRequestDto(int ChatId, int MessageId);
public sealed record DeleteMessageResponseDto(bool Success, string? Error = null, int ChatId = 0, int MessageId = 0);
public sealed record MessageDeletedDto(int ChatId, int MessageId, int? ThreadRootMessageId = null, int? UpdatedCommentCount = null);

public sealed record SendFileRequestDto(
    int ChatId,
    string FileName,
    string Base64Data,
    string? Caption = null,
    int? ReplyToMessageId = null,
    int? ThreadRootMessageId = null);
public sealed record SendFileResponseDto(bool Success, string? Error = null);

public sealed record DownloadFileRequestDto(int ChatId, int MessageId);
public sealed record DownloadFileResponseDto(
    bool Success,
    string? Error = null,
    string? FileName = null,
    string? Base64Data = null);

public sealed record GroupMemberDto(
    int UserId,
    string Username,
    DateTime JoinedAtUtc,
    string Role = "Member",
    bool IsOnline = false,
    int AvatarVersion = 0,
    UserStatus Status = UserStatus.Online);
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

public record LeaveGroupRequestDto(int ChatId);
public record LeaveGroupResponseDto(bool Success, string? Error = null, int? ChatId = null);
public record GroupRoleUpdatedDto(int ChatId, string Role);

public sealed record RemoveGroupMemberRequestDto(int ChatId, int TargetUserId);
public sealed record RemoveGroupMemberResponseDto(bool Success, string? Error = null, int ChatId = 0, int TargetUserId = 0);
public sealed record UpdateMemberRoleRequestDto(int ChatId, int TargetUserId, string Role);
public sealed record UpdateMemberRoleResponseDto(bool Success, string? Error = null, int ChatId = 0, int TargetUserId = 0, string Role = "");
public sealed record MemberRoleUpdatedDto(int ChatId, int TargetUserId, string Role);
public sealed record TypingStatusDto(int ChatId, int UserId, string Username, bool IsTyping);

public sealed record ContactDto(
    int UserId, string Username,
    DateTime AddedAtUtc,
    bool IsOnline = false,
    int AvatarVersion = 0,
    UserStatus Status = UserStatus.Online);
public sealed record GetContactsRequestDto();
public sealed record GetContactsResponseDto(bool Success, string? Error = null, List<ContactDto>? Contacts = null);
public sealed record AddContactRequestDto(string Username);
public sealed record AddContactResponseDto(bool Success, string? Error = null, ContactDto? Contact = null);
public sealed record RemoveContactRequestDto(int ContactUserId);
public sealed record RemoveContactResponseDto(bool Success, string? Error = null, int ContactUserId = 0);

public sealed record UserStatusChangedDto(
    int UserId,
    string Username,
    bool IsOnline,
    UserStatus Status = UserStatus.Online);

public sealed record UpdateUsernameRequestDto(string NewUsername);
public sealed record UpdateUsernameResponseDto(bool Success, string? Error = null, string? Username = null);
public sealed record UserUsernameChangedDto(int UserId, string OldUsername, string NewUsername);

public sealed record PinnedMessageDto(
    int MessageId,
    string Sender,
    string Preview,
    DateTime PinnedAtUtc);

public sealed record PinMessageRequestDto(int ChatId, int? MessageId, bool IsPinned = true);
public sealed record PinMessageResponseDto(
    bool Success,
    string? Error = null,
    int ChatId = 0,
    int? PinnedMessageId = null,
    string? PinnedSender = null,
    string? PinnedPreview = null,
    List<PinnedMessageDto>? PinnedMessages = null);
public sealed record MessagePinnedDto(
    int ChatId,
    int? PinnedMessageId,
    string? PinnedSender,
    string? PinnedPreview,
    List<PinnedMessageDto>? PinnedMessages = null);

public sealed record ReactionSummaryDto(
    string Emoji,
    int Count,
    List<string> Usernames);

public sealed record ToggleReactionRequestDto(int ChatId, int MessageId, string Emoji);
public sealed record ToggleReactionResponseDto(
    bool Success,
    string? Error = null,
    int ChatId = 0,
    int MessageId = 0,
    List<ReactionSummaryDto>? Reactions = null);
public sealed record MessageReactionsUpdatedDto(
    int ChatId,
    int MessageId,
    List<ReactionSummaryDto> Reactions);
    
public sealed record ForwardMessageRequestDto(int SourceChatId, int MessageId, int TargetChatId);
public sealed record ForwardMessageResponseDto(bool Success, string? Error = null);

public sealed record MessageCommentDto(
    int Id,
    int MessageId,
    int ChatId,
    int SenderId,
    string Sender,
    string Text,
    DateTime SentAtUtc);

public sealed record GetCommentsRequestDto(int ChatId, int MessageId);
public sealed record GetCommentsResponseDto(
    bool Success,
    string? Error = null,
    int ChatId = 0,
    int MessageId = 0,
    List<MessageCommentDto>? Comments = null);

public sealed record AddCommentRequestDto(int ChatId, int MessageId, string Text);
public sealed record AddCommentResponseDto(
    bool Success,
    string? Error = null,
    MessageCommentDto? Comment = null,
    int CommentCount = 0);

public sealed record CommentAddedDto(
    int ChatId,
    int MessageId,
    MessageCommentDto Comment,
    int CommentCount);

public sealed record PublicChannelDto(
    int ChatId,
    string Title,
    int SubscribersCount,
    bool IsSubscribed,
    bool CommentsEnabled);

public sealed record SearchChannelsRequestDto(string? Query = null);
public sealed record SearchChannelsResponseDto(
    bool Success,
    string? Error = null,
    List<PublicChannelDto>? Channels = null);

public sealed record SubscribeChannelRequestDto(int ChatId);
public sealed record SubscribeChannelResponseDto(
    bool Success,
    string? Error = null,
    ChatDto? Chat = null);
public sealed record FileItemDto(
    int ChatId,
    string ChatTitle,
    bool IsGroup,
    int MessageId,
    string Sender,
    string FileName,
    long Size,
    bool IsMedia,
    DateTime SentAtUtc,
    string? Caption = null);

public sealed record GetFilesRequestDto();
public sealed record GetFilesResponseDto(bool Success, string? Error = null, List<FileItemDto>? Files = null);
