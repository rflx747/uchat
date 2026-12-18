using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public sealed record ChatResult<T>(T? Value, string? Error)
{
    public bool Success => Error is null;
}

public sealed record ChatCreatedResult(ChatCreatedDto Dto, int[] MemberIds);

public sealed record NewMessageResult(NewMessageDto Dto, int[] MemberIds);

public sealed record MessageEditResult(MessageEditedDto Dto, int[] MemberIds);

public sealed record MessageDeleteResult(MessageDeletedDto Dto, int[] MemberIds);

public sealed record AddMemberResult(
    AddGroupMemberResponseDto Response,
    int? AddedUserId = null,
    string? ChatTitle = null,
    bool IsStudyGroup = false,
    bool IsChannel = false);

public sealed record GroupRenameResult(GroupRenamedDto Dto, int[] MemberIds);

public sealed record ChatDeleteResult(ChatDeletedDto Dto, int[] MemberIds);

public sealed record UpdateUsernameResult(
    UpdateUsernameResponseDto Response,
    UserUsernameChangedDto? ChangedEvent = null);


public sealed record MessagePinnedResult(MessagePinnedDto Dto, int[] MemberIds);
public sealed record MessageReactionsResult(MessageReactionsUpdatedDto Dto, int[] MemberIds);
public sealed record CommentAddedResult(CommentAddedDto Dto, int[] MemberIds);
