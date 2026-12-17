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

public partial class ChatService
{
    private const int MaxMessageLength = 4000;
    private const int MaxFileSizeBytes = 10 * 1024 * 1024;

    private static readonly HashSet<string> MediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".mp4", ".mov", ".avi", ".mkv", ".webm"
    };

    private static bool IsMediaFile(string fileName) =>
        MediaExtensions.Contains(Path.GetExtension(fileName));

    public async Task<CreateGroupResponseDto> CreateGroupAsync(int userId, CreateGroupRequestDto req)
    {
        var title = req.Title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(title))
            return new CreateGroupResponseDto(false, "Group name cannot be empty.");

        if (title.Length > 60)
            return new CreateGroupResponseDto(false, "Group name is too long (max 60).");

        await using var db = new AppDbContext();

        bool isChannel = req.IsChannel;
        bool isStudyGroup = !isChannel && req.IsStudyGroup;

        var chat = new Chat
        {
            Title = title,
            IsGroup = true,
            IsStudyGroup = isStudyGroup,
            IsChannel = isChannel,
            CommentsEnabled = isChannel && req.CommentsEnabled,
            IsPublic = isChannel && req.IsPublic,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.Chats.Add(chat);
        await db.SaveChangesAsync();

        db.ChatMembers.Add(new ChatMember
        {
            ChatId = chat.Id,
            UserId = userId,
            Role = "Admin"
        });
        await db.SaveChangesAsync();

        var dto = new ChatDto(
            chat.Id,
            chat.Title,
            chat.IsGroup,
            chat.IsStudyGroup,
            Role: "Admin",
            IsChannel: chat.IsChannel,
            CommentsEnabled: chat.CommentsEnabled,
            IsPublic: chat.IsPublic);
        return new CreateGroupResponseDto(true, null, dto);
    }

    private static string BuildMessagePreview(string? content, string? attachmentName, bool isMedia)
    {
        if (!string.IsNullOrWhiteSpace(content))
        {
            var singleLine = content.Replace("\r", " ").Replace("\n", " ").Trim();
            return singleLine.Length > 80 ? singleLine[..80] + "..." : singleLine;
        }

        if (!string.IsNullOrWhiteSpace(attachmentName))
            return isMedia ? $"Photo: {attachmentName}" : $"File: {attachmentName}";

        return "Message";
    }

    private static async Task<(int? Id, string? Sender, string? Text)> ResolveReplyAsync(
        AppDbContext db,
        int chatId,
        int? replyToMessageId,
        int? threadRootMessageId = null)
    {
        if (!replyToMessageId.HasValue || replyToMessageId.Value <= 0)
            return (null, null, null);

        var target = await db.Messages
            .Where(m => m.Id == replyToMessageId.Value
                     && m.ChatId == chatId
                     && !m.IsDeleted
                     && m.ThreadRootMessageId == threadRootMessageId)
            .Select(m => new { m.Id, Sender = m.Sender.Username, m.Content, m.AttachmentName, m.IsMedia })
            .FirstOrDefaultAsync();

        if (target is null)
            return (null, null, null);

        return (target.Id, target.Sender, BuildMessagePreview(target.Content, target.AttachmentName, target.IsMedia));
    }

    public async Task<int[]> GetOtherMemberIdsAsync(int chatId, int excludeUserId)
    {
        await using var db = new AppDbContext();
        return await db.ChatMembers
            .Where(cm => cm.ChatId == chatId && cm.UserId != excludeUserId)
            .Select(cm => cm.UserId)
            .ToArrayAsync();
    }

    public async Task<GetChatsResponseDto> GetUserChatsAsync(int userId, IReadOnlySet<int> onlineUserIds)
    {
        await using var db = new AppDbContext();

        var rawChats = await db.ChatMembers
            .Where(cm => cm.UserId == userId)
            .Select(cm => new
            {
                cm.Chat.Id,
                cm.Chat.Title,
                cm.Chat.IsGroup,
                cm.Chat.IsStudyGroup,
                cm.Chat.IsChannel,
                cm.Chat.CommentsEnabled,
                cm.Chat.IsPublic,
                cm.Chat.CreatedAtUtc,
                cm.Chat.PinnedMessageId,
                cm.IsPinned,
                cm.PinnedAtUtc,
                cm.IsMuted,
                cm.Role,
                cm.LastReadMessageId,
                OtherUserId = cm.Chat.Members
                    .Where(m => m.UserId != userId)
                    .Select(m => m.UserId)
                    .FirstOrDefault()
            })
            .ToListAsync();

            var blockedByMeIds = await GetBlockedByMeIdsAsync(db, userId);
            if (blockedByMeIds.Count > 0)
            {
                rawChats = rawChats
                    .Where(c => c.IsGroup || !blockedByMeIds.Contains(c.OtherUserId))
                    .ToList();
            }

        var chatIds = rawChats.Select(c => c.Id).ToList();

        var lastMessageTimes = await db.Messages
            .Where(m => chatIds.Contains(m.ChatId) && !m.IsDeleted && m.ThreadRootMessageId == null)
            .GroupBy(m => m.ChatId)
            .Select(g => new { ChatId = g.Key, LastSentAt = g.Max(m => m.SentAtUtc) })
            .ToDictionaryAsync(x => x.ChatId, x => x.LastSentAt);

        var unreadCounts = await db.Messages
            .Where(m => chatIds.Contains(m.ChatId) && !m.IsDeleted && m.ThreadRootMessageId == null && m.SenderId != userId)
            .Join(
                db.ChatMembers.Where(cm => cm.UserId == userId),
                m => m.ChatId,
                cm => cm.ChatId,
                (m, cm) => new { m.ChatId, m.Id, cm.LastReadMessageId })
            .Where(x => x.Id > x.LastReadMessageId)
            .GroupBy(x => x.ChatId)
            .Select(g => new { ChatId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ChatId, x => x.Count);

        var otherReadMax = await db.ChatMembers
            .Where(cm => chatIds.Contains(cm.ChatId) && cm.UserId != userId)
            .GroupBy(cm => cm.ChatId)
            .Select(g => new { ChatId = g.Key, MaxReadId = g.Max(cm => cm.LastReadMessageId) })
            .ToDictionaryAsync(x => x.ChatId, x => x.MaxReadId);

        var pinnedMsgIds = rawChats
            .Where(c => c.PinnedMessageId.HasValue)
            .Select(c => c.PinnedMessageId!.Value)
            .Distinct()
            .ToList();

        var pinnedMessages = pinnedMsgIds.Count == 0
            ? new Dictionary<int, (string Sender, string Preview)>()
            : (await db.Messages
                .Where(m => pinnedMsgIds.Contains(m.Id) && !m.IsDeleted)
                .Select(m => new { m.Id, Sender = m.Sender.Username, m.Content, m.AttachmentName, m.IsMedia })
                .ToListAsync())
                .ToDictionary(
                    m => m.Id,
                    m => (Sender: m.Sender, Preview: BuildMessagePreview(m.Content, m.AttachmentName, m.IsMedia)));

        var rawPinned = await db.ChatPinnedMessages
            .Where(p => chatIds.Contains(p.ChatId) && !p.Message.IsDeleted)
            .OrderByDescending(p => p.PinnedAtUtc)
            .ThenByDescending(p => p.MessageId)
            .Select(p => new
            {
                p.ChatId,
                p.MessageId,
                Sender = p.Message.Sender.Username,
                p.Message.Content,
                p.Message.AttachmentName,
                p.Message.IsMedia,
                p.PinnedAtUtc
            })
            .ToListAsync();

        var pinnedByChat = rawPinned
            .GroupBy(p => p.ChatId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(p => new PinnedMessageDto(
                    p.MessageId,
                    p.Sender,
                    BuildMessagePreview(p.Content, p.AttachmentName, p.IsMedia),
                    p.PinnedAtUtc)).ToList());

        var otherUserIds = rawChats
            .Where(c => !c.IsGroup && c.OtherUserId != 0)
            .Select(c => c.OtherUserId)
            .Distinct()
            .ToList();

        var partners = await db.Users
            .Where(u => otherUserIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => new { u.Username, u.AvatarVersion });

        var visibleOnlineIds = await GetVisibleOnlineUserIdsAsync(db, userId, otherUserIds, onlineUserIds);

        var chats = rawChats
            .OrderByDescending(c =>
                lastMessageTimes.TryGetValue(c.Id, out var lastSentAt)
                    ? lastSentAt
                    : c.CreatedAtUtc)
            .Select(c =>
            {
                partners.TryGetValue(c.OtherUserId, out var partner);
                var title = (c.IsGroup
                    ? c.Title
                    : (partner?.Username ?? c.Title)) ?? $"Chat #{c.Id}";

                int? otherId = !c.IsGroup && c.OtherUserId != 0 ? c.OtherUserId : null;
                bool isOnline = otherId.HasValue && visibleOnlineIds.Contains(otherId.Value);
                int unread = unreadCounts.TryGetValue(c.Id, out var count) ? count : 0;
                int avatarVersion = partner?.AvatarVersion ?? 0;
                int otherLastRead = otherReadMax.TryGetValue(c.Id, out var maxRead) ? maxRead : 0;

                List<PinnedMessageDto> chatPins;
                if (pinnedByChat.TryGetValue(c.Id, out var pinsList) && pinsList.Count > 0)
                {
                    chatPins = pinsList;
                }
                else if (c.PinnedMessageId.HasValue && pinnedMessages.TryGetValue(c.PinnedMessageId.Value, out var pinInfo))
                {
                    chatPins =
                    [
                        new PinnedMessageDto(c.PinnedMessageId.Value, pinInfo.Sender, pinInfo.Preview, c.CreatedAtUtc)
                    ];
                }
                else
                {
                    chatPins = [];
                }

                var latestPin = chatPins.FirstOrDefault();
                DateTime? lastMessageAtUtc = lastMessageTimes.TryGetValue(c.Id, out var msgTime)
                    ? msgTime
                    : null;

                return new ChatDto(
                    c.Id,
                    title,
                    c.IsGroup,
                    c.IsStudyGroup,
                    c.IsPinned,
                    c.PinnedAtUtc,
                    c.IsMuted,
                    c.Role,
                    otherId,
                    isOnline,
                    unread,
                    avatarVersion,
                    otherLastRead,
                    latestPin?.MessageId,
                    latestPin?.Sender,
                    latestPin?.Preview,
                    chatPins,
                    otherId.HasValue ? UserPresence.Of(otherId.Value) : UserStatus.Online,
                    c.IsChannel,
                    lastMessageAtUtc,
                    c.CommentsEnabled,
                    c.IsPublic);
            })
            .ToList();

        return new GetChatsResponseDto(true, null, chats);
    }

    public async Task<GetMessagesResponseDto> GetChatMessagesAsync(
        int userId,
        int chatId,
        int? afterMessageId = null,
        int? threadRootMessageId = null)
    {
        await using var db = new AppDbContext();

        var member = await db.ChatMembers
            .FirstOrDefaultAsync(cm => cm.ChatId == chatId && cm.UserId == userId);

        if (member is null)
        {
            if (threadRootMessageId.HasValue)
                return new GetMessagesResponseDto(false, "Access denied.");

            bool isBanned = await db.ChatBans
                .AnyAsync(b => b.ChatId == chatId && b.UserId == userId);
            if (isBanned)
                return new GetMessagesResponseDto(false, "You were removed from this channel by an admin.");

            bool isPublicChannel = await db.Chats
                .AnyAsync(c => c.Id == chatId && c.IsChannel && c.IsPublic);
            if (!isPublicChannel)
                return new GetMessagesResponseDto(false, "Access denied.");
        }

        if (threadRootMessageId.HasValue)
        {
            var threadError = await ValidateThreadCommentAsync(db, chatId, threadRootMessageId.Value);
            if (threadError is not null)
                return new GetMessagesResponseDto(false, threadError);
        }

        var query = db.Messages
            .Where(m => m.ChatId == chatId
                     && !m.IsDeleted
                     && m.ThreadRootMessageId == threadRootMessageId);

        if (afterMessageId.HasValue)
            query = query.Where(m => m.Id > afterMessageId.Value);

        var rawMessages = await query
            .OrderBy(m => m.SentAtUtc)
            .Select(m => new
            {
                m.ChatId,
                Sender = m.Sender.Username,
                m.Content,
                m.SentAtUtc,
                m.Id,
                m.EditedAtUtc,
                m.IsDeleted,
                m.AttachmentName,
                m.AttachmentSize,
                m.IsMedia,
                m.ReplyToMessageId,
                ReplySender = m.ReplyToMessage != null ? m.ReplyToMessage.Sender.Username : null,
                ReplyContent = m.ReplyToMessage != null ? m.ReplyToMessage.Content : null,
                ReplyAttachment = m.ReplyToMessage != null ? m.ReplyToMessage.AttachmentName : null,
                ReplyIsMedia = m.ReplyToMessage != null && m.ReplyToMessage.IsMedia,
                ReplyIsDeleted = m.ReplyToMessage != null && m.ReplyToMessage.IsDeleted,
                m.ForwardedFromSender,
                m.ThreadRootMessageId
            })
            .ToListAsync();


        var msgIds = rawMessages.Select(m => m.Id).ToList();
        var reactionsByMessage = new Dictionary<int, List<ReactionSummaryDto>>();
        if (msgIds.Count > 0)
        {
            var rawReactions = await db.MessageReactions
                .Where(r => msgIds.Contains(r.MessageId))
                .OrderBy(r => r.CreatedAtUtc)
                .Select(r => new
                {
                    r.MessageId,
                    r.Emoji,
                    Username = r.User.Username
                })
                .ToListAsync();

            reactionsByMessage = rawReactions
                .GroupBy(r => r.MessageId)
                .ToDictionary(
                    g => g.Key,
                    g => g.GroupBy(x => x.Emoji)
                        .Select(eg => new ReactionSummaryDto(
                            eg.Key,
                            eg.Count(),
                            eg.Select(x => x.Username).ToList()))
                        .ToList());
        }

        var commentCounts = new Dictionary<int, int>();
        if (!threadRootMessageId.HasValue)
        {
            var loadedMessageIds = rawMessages.Select(m => m.Id).ToList();
            if (loadedMessageIds.Count > 0)
            {
                commentCounts = await db.Messages
                    .Where(m => m.ChatId == chatId
                             && !m.IsDeleted
                             && m.ThreadRootMessageId.HasValue
                             && loadedMessageIds.Contains(m.ThreadRootMessageId.Value))
                    .GroupBy(m => m.ThreadRootMessageId!.Value)
                    .Select(g => new { MessageId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.MessageId, x => x.Count);
            }
        }

        var messages = rawMessages
            .Select(m => new NewMessageDto(
                m.ChatId,
                m.Sender,
                m.Content,
                m.SentAtUtc,
                m.Id,
                m.EditedAtUtc,
                m.IsDeleted,
                m.AttachmentName,
                m.AttachmentSize,
                m.IsMedia,
                m.ReplyToMessageId,
                m.ReplyToMessageId.HasValue ? (m.ReplyIsDeleted ? "Deleted message" : m.ReplySender) : null,
                m.ReplyToMessageId.HasValue
                    ? (m.ReplyIsDeleted ? "Message was deleted" : BuildMessagePreview(m.ReplyContent, m.ReplyAttachment, m.ReplyIsMedia))
                    : null,
                m.ForwardedFromSender,
                reactionsByMessage.TryGetValue(m.Id, out var msgReactions) ? msgReactions : null,
                CommentCount: commentCounts.GetValueOrDefault(m.Id, 0),
                ThreadRootMessageId: m.ThreadRootMessageId))
            .ToList();

        if (member != null && !threadRootMessageId.HasValue && messages.Count > 0)
        {
            int maxId = messages.Max(m => m.MessageId);
            if (maxId > member.LastReadMessageId)
            {
                member.LastReadMessageId = maxId;
                await db.SaveChangesAsync();
            }
        }

        return new GetMessagesResponseDto(true, null, chatId, messages, threadRootMessageId);
    }

    public async Task<MarkChatReadResponseDto> MarkChatReadAsync(int userId, MarkChatReadRequestDto req)
    {
        await using var db = new AppDbContext();

        var member = await db.ChatMembers
            .FirstOrDefaultAsync(cm => cm.ChatId == req.ChatId && cm.UserId == userId);

        if (member is null)
            return new MarkChatReadResponseDto(false, "Access denied.");

        if (req.LastReadMessageId > member.LastReadMessageId)
        {
            member.LastReadMessageId = req.LastReadMessageId;
            await db.SaveChangesAsync();
        }

        return new MarkChatReadResponseDto(true, null, req.ChatId, member.LastReadMessageId);
    }
    
    public async Task<ChatResult<ChatCreatedResult>> CreateChatAsync(int userId, CreateChatRequestDto dto)
    {
        var login = dto.Username?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(login))
            return new(null, "Enter the username of the person you want to chat with.");

        await using var db = new AppDbContext();

        var loginLower = login.ToLower();
        var partner = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == loginLower);
        if (partner is null)
            return new(null, $"User '{login}' not found.");

        if (partner.Id == userId)
         return new(null, "You can't create a chat with yourself.");

        if (await IsBlockedAsync(db, userId, partner.Id))
            return new(null, "You have blocked this user. Unblock them first.");

        bool partnerBlockedMe = await IsBlockedAsync(db, partner.Id, userId);

        var existingChatId = await db.Chats
            .Where(c => !c.IsGroup
                        && c.Members.Any(m => m.UserId == userId)
                        && c.Members.Any(m => m.UserId == partner.Id))
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync();

        if (existingChatId is int existingId)
        {
            await EnsureContactAsync(db, userId, partner.Id);
            int[] recipients = partnerBlockedMe ? [userId] : [userId, partner.Id];
            return new(new ChatCreatedResult(
                new ChatCreatedDto(existingId, partner.Username, OtherUserId: partner.Id, AvatarVersion: partner.AvatarVersion),
                recipients), null);
        }

        if (!partner.AllowSearchByUsername)
            return new(null, "This user does not allow finding them by username.");

        if (partnerBlockedMe)
            return new(null, "You cannot start a chat with this user.");

        var chat = new Chat
        {
            IsGroup = false,
            CreatedAtUtc = DateTime.UtcNow
        };
        chat.Members.Add(new ChatMember { UserId = userId });
        chat.Members.Add(new ChatMember { UserId = partner.Id });

        db.Chats.Add(chat);
        await db.SaveChangesAsync();

        await EnsureContactAsync(db, userId, partner.Id);

        return new(new ChatCreatedResult(
            new ChatCreatedDto(chat.Id, partner.Username, OtherUserId: partner.Id, AvatarVersion: partner.AvatarVersion),
            [userId, partner.Id]), null);
    }

    private static async Task EnsureContactAsync(AppDbContext db, int userId, int contactUserId)
    {
        bool exists = await db.Contacts
            .AnyAsync(uc => uc.UserId == userId && uc.ContactUserId == contactUserId);
        if (!exists)
        {
            db.Contacts.Add(new UserContact
            {
                UserId = userId,
                ContactUserId = contactUserId,
                AddedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
    }

    private static async Task<string?> CheckChannelPostPermissionAsync(AppDbContext db, int chatId, int userId)
    {
        var info = await db.ChatMembers
            .Where(cm => cm.ChatId == chatId && cm.UserId == userId)
            .Select(cm => new { cm.Chat.IsChannel, cm.Role })
            .FirstOrDefaultAsync();

        if (info is not null && info.IsChannel
            && !string.Equals(info.Role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            return "Only channel admins can post messages.";
        }

        return null;
    }

    private static async Task<string?> ValidateThreadCommentAsync(AppDbContext db, int chatId, int threadRootMessageId)
    {
        var chat = await db.Chats
            .Where(c => c.Id == chatId)
            .Select(c => new { c.IsChannel, c.CommentsEnabled })
            .FirstOrDefaultAsync();

        if (chat is null || !chat.IsChannel)
            return "Comments are only available in channels.";
        if (!chat.CommentsEnabled)
            return "Comments are disabled in this channel.";

        bool rootExists = await db.Messages
            .AnyAsync(m => m.Id == threadRootMessageId
                        && m.ChatId == chatId
                        && !m.IsDeleted
                        && m.ThreadRootMessageId == null);

        return rootExists ? null : "Original post not found.";
    }

    public async Task<ChatResult<NewMessageResult>> SendMessageAsync(int userId, string username, SendMessageRequestDto dto)
    {
        var text = dto.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
            return new(null, "Message can't be empty.");
        if (text.Length > MaxMessageLength)
            return new(null, $"Message is too long (max {MaxMessageLength} characters).");

        await using var db = new AppDbContext();

        var memberIds = await db.ChatMembers
            .Where(cm => cm.ChatId == dto.ChatId)
            .Select(cm => cm.UserId)
            .ToArrayAsync();

        if (!memberIds.Contains(userId))
            return new(null, $"You are not a member of chat #{dto.ChatId}.");

        if (dto.ThreadRootMessageId is int rootId)
        {
            var threadError = await ValidateThreadCommentAsync(db, dto.ChatId, rootId);
            if (threadError is not null)
                return new(null, threadError);
        }
        else
        {
            var channelError = await CheckChannelPostPermissionAsync(db, dto.ChatId, userId);
            if (channelError is not null)
                return new(null, channelError);
        }

        var (recipients, blockError) = await ResolveMessageDeliveryRecipientsAsync(db, dto.ChatId, userId, memberIds);
        if (blockError is not null)
            return new(null, blockError);

        var (replyId, replySender, replyText) = await ResolveReplyAsync(db, dto.ChatId, dto.ReplyToMessageId, dto.ThreadRootMessageId);

        var message = new Message
        {
            ChatId = dto.ChatId,
            SenderId = userId,
            Content = text,
            SentAtUtc = DateTime.UtcNow,
            ReplyToMessageId = replyId,
            ThreadRootMessageId = dto.ThreadRootMessageId
        };

        db.Messages.Add(message);
        await db.SaveChangesAsync();

        int commentCount = 0;
        if (dto.ThreadRootMessageId is int commentRootId)
        {
            commentCount = await db.Messages
                .CountAsync(m => m.ChatId == dto.ChatId && m.ThreadRootMessageId == commentRootId && !m.IsDeleted);
        }

        var result = new NewMessageDto(
            message.ChatId,
            username,
            message.Content,
            message.SentAtUtc,
            message.Id,
            ReplyToMessageId: replyId,
            ReplyToSender: replySender,
            ReplyToText: replyText,
            CommentCount: commentCount,
            ThreadRootMessageId: dto.ThreadRootMessageId);

        return new(new NewMessageResult(result, recipients), null);
    }

    public async Task<ChatResult<MessageEditResult>> EditMessageAsync(int userId, EditMessageRequestDto req)
    {
        var text = req.Text?.Trim() ?? string.Empty;
        if (text.Length > MaxMessageLength)
            return new(null, $"Message is too long (max {MaxMessageLength} characters).");

        await using var db = new AppDbContext();

        var memberIds = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .Select(cm => cm.UserId)
            .ToArrayAsync();

        if (!memberIds.Contains(userId))
            return new(null, "Access denied.");

        var message = await db.Messages
            .FirstOrDefaultAsync(m => m.Id == req.MessageId && m.ChatId == req.ChatId);

        if (message is null || message.IsDeleted)
            return new(null, "Message not found.");

        if (message.SenderId != userId)
            return new(null, "You can only edit your own messages.");

        if (message.AttachmentName is null && text.Length == 0)
            return new(null, "Message can't be empty.");

        message.Content = text;
        message.EditedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var dto = new MessageEditedDto(message.ChatId, message.Id, message.Content, message.EditedAtUtc.Value);
        return new(new MessageEditResult(dto, memberIds), null);
    }

    public async Task<ChatResult<MessageDeleteResult>> DeleteMessageAsync(int userId, DeleteMessageRequestDto req)
    {
        await using var db = new AppDbContext();

        var members = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .Select(cm => new { cm.UserId, cm.Role })
            .ToListAsync();

        var currentMember = members.FirstOrDefault(m => m.UserId == userId);
        if (currentMember is null)
            return new(null, "Access denied.");

        var message = await db.Messages
            .FirstOrDefaultAsync(m => m.Id == req.MessageId && m.ChatId == req.ChatId);

        if (message is null || message.IsDeleted)
            return new(null, "Message not found.");

        bool isAdmin = string.Equals(currentMember.Role, "Admin", StringComparison.OrdinalIgnoreCase);
        bool canDelete = message.SenderId == userId || (message.ThreadRootMessageId.HasValue && isAdmin);
        if (!canDelete)
            return new(null, "You can only delete your own messages.");

        message.IsDeleted = true;
        var pinnedEntry = await db.ChatPinnedMessages
            .FirstOrDefaultAsync(p => p.ChatId == req.ChatId && p.MessageId == message.Id);
        if (pinnedEntry is not null)
            db.ChatPinnedMessages.Remove(pinnedEntry);

        var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == req.ChatId);
        if (chat is not null && chat.PinnedMessageId == message.Id)
        {
            chat.PinnedMessageId = await db.ChatPinnedMessages
                .Where(p => p.ChatId == req.ChatId && p.MessageId != message.Id && !p.Message.IsDeleted)
                .OrderByDescending(p => p.PinnedAtUtc)
                .ThenByDescending(p => p.MessageId)
                .Select(p => (int?)p.MessageId)
                .FirstOrDefaultAsync();
        }
        await db.SaveChangesAsync();

        int? updatedCommentCount = null;
        if (message.ThreadRootMessageId is int rootId)
        {
            updatedCommentCount = await db.Messages
                .CountAsync(m => m.ChatId == req.ChatId && m.ThreadRootMessageId == rootId && !m.IsDeleted);
        }

        var memberIds = members.Select(m => m.UserId).ToArray();
        var dto = new MessageDeletedDto(message.ChatId, message.Id, message.ThreadRootMessageId, updatedCommentCount);
        return new(new MessageDeleteResult(dto, memberIds), null);
    }

    public async Task<ChatResult<NewMessageResult>> SendFileAsync(int userId, string username, SendFileRequestDto req)
    {
        var rawFileName = Path.GetFileName(req.FileName?.Trim() ?? string.Empty);
        if (string.IsNullOrWhiteSpace(rawFileName))
            return new(null, "Invalid file name.");

        if (string.IsNullOrWhiteSpace(req.Base64Data))
            return new(null, "File data is empty.");

        var caption = req.Caption?.Trim() ?? string.Empty;
        if (caption.Length > MaxMessageLength)
            return new(null, $"Caption is too long (max {MaxMessageLength} characters).");

        byte[] fileBytes;
        try
        {
            fileBytes = Convert.FromBase64String(req.Base64Data);
        }
        catch
        {
            return new(null, "Corrupted file data.");
        }

        if (fileBytes.Length == 0)
            return new(null, "File is empty.");

        if (fileBytes.Length > MaxFileSizeBytes)
            return new(null, "File size cannot exceed 10 MB.");

        await using var db = new AppDbContext();

        var memberIds = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .Select(cm => cm.UserId)
            .ToArrayAsync();

        if (!memberIds.Contains(userId))
            return new(null, $"You are not a member of chat #{req.ChatId}.");

        if (req.ThreadRootMessageId is int rootId)
        {
            var threadError = await ValidateThreadCommentAsync(db, req.ChatId, rootId);
            if (threadError is not null)
                return new(null, threadError);
        }
        else
        {
            var channelError = await CheckChannelPostPermissionAsync(db, req.ChatId, userId);
            if (channelError is not null)
                return new(null, channelError);
        }

        var (recipients, blockError) = await ResolveMessageDeliveryRecipientsAsync(db, req.ChatId, userId, memberIds);
            if (blockError is not null)
                return new(null, blockError);

        var uploadsDir = Path.Combine(AppContext.BaseDirectory, "uploads");
        Directory.CreateDirectory(uploadsDir);

        var storedName = $"{Guid.NewGuid():N}_{rawFileName}";
        var fullPath = Path.Combine(uploadsDir, storedName);
        await File.WriteAllBytesAsync(fullPath, fileBytes);

        var (replyId, replySender, replyText) = await ResolveReplyAsync(db, req.ChatId, req.ReplyToMessageId, req.ThreadRootMessageId);

        bool isMedia = IsMediaFile(rawFileName);
        var message = new Message
        {
            ChatId = req.ChatId,
            SenderId = userId,
            Content = caption,
            SentAtUtc = DateTime.UtcNow,
            AttachmentName = rawFileName,
            AttachmentStoredName = storedName,
            AttachmentSize = fileBytes.Length,
            IsMedia = isMedia,
            ReplyToMessageId = replyId,
            ThreadRootMessageId = req.ThreadRootMessageId
        };

        db.Messages.Add(message);
        await db.SaveChangesAsync();

        int commentCount = 0;
        if (req.ThreadRootMessageId is int commentRootId)
        {
            commentCount = await db.Messages
                .CountAsync(m => m.ChatId == req.ChatId && m.ThreadRootMessageId == commentRootId && !m.IsDeleted);
        }

        var result = new NewMessageDto(
            message.ChatId,
            username,
            message.Content,
            message.SentAtUtc,
            message.Id,
            null,
            false,
            message.AttachmentName,
            message.AttachmentSize,
            message.IsMedia,
            replyId,
            replySender,
            replyText,
            CommentCount: commentCount,
            ThreadRootMessageId: req.ThreadRootMessageId);

        return new(new NewMessageResult(result, recipients), null);
    }

    public async Task<DownloadFileResponseDto> DownloadFileAsync(int userId, DownloadFileRequestDto req)
    {
        await using var db = new AppDbContext();

        bool isMember = await db.ChatMembers
            .AnyAsync(cm => cm.ChatId == req.ChatId && cm.UserId == userId);

        if (!isMember)
            return new DownloadFileResponseDto(false, "Access denied.");

        var message = await db.Messages
            .FirstOrDefaultAsync(m =>
                m.Id == req.MessageId &&
                m.ChatId == req.ChatId &&
                !m.IsDeleted &&
                m.AttachmentStoredName != null);

        if (message is null || string.IsNullOrEmpty(message.AttachmentStoredName))
            return new DownloadFileResponseDto(false, "File not found.");

        var fullPath = Path.Combine(AppContext.BaseDirectory, "uploads", message.AttachmentStoredName);
        if (!File.Exists(fullPath))
            return new DownloadFileResponseDto(false, "File no longer exists on the server.");

        var bytes = await File.ReadAllBytesAsync(fullPath);
        return new DownloadFileResponseDto(true, null, message.AttachmentName, Convert.ToBase64String(bytes));
    }
    
    public async Task<AddMemberResult> AddGroupMemberAsync(int requesterId, AddGroupMemberRequestDto req, IReadOnlySet<int> onlineUserIds)
    {
        var login = req.Username?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(login))
            return new(new AddGroupMemberResponseDto(false, "Enter a username."));

        await using var db = new AppDbContext();

        var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == req.ChatId && c.IsGroup);
        if (chat is null)
            return new(new AddGroupMemberResponseDto(false, "Group not found."));

        var requesterMember = await db.ChatMembers
            .FirstOrDefaultAsync(cm => cm.ChatId == req.ChatId && cm.UserId == requesterId);
        if (requesterMember is null)
            return new(new AddGroupMemberResponseDto(false, "You are not a member of this group."));
        if (!string.Equals(requesterMember.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            return new(new AddGroupMemberResponseDto(false, "Only group admins can add members."));

        var loginLower = login.ToLower();
        var targetUser = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == loginLower);
        if (targetUser is null)
            return new(new AddGroupMemberResponseDto(false, $"User '{login}' not found."));

        if (await IsBlockedAsync(db, requesterId, targetUser.Id))
            return new(new AddGroupMemberResponseDto(false, "You have blocked this user. Unblock them first."));

        if (await IsBlockedAsync(db, targetUser.Id, requesterId))
            return new(new AddGroupMemberResponseDto(false, "You cannot add this user to a group."));

        if (!targetUser.AllowSearchByUsername)
            return new(new AddGroupMemberResponseDto(false, "This user does not allow finding them by username."));

        bool alreadyMember = await db.ChatMembers
            .AnyAsync(cm => cm.ChatId == req.ChatId && cm.UserId == targetUser.Id);
        if (alreadyMember)
            return new(new AddGroupMemberResponseDto(false, $"User '{targetUser.Username}' is already in this group."));

        var member = new ChatMember
        {
            ChatId = req.ChatId,
            UserId = targetUser.Id,
            JoinedAtUtc = DateTime.UtcNow,
            Role = "Member"
        };

        var existingBan = await db.ChatBans
            .FirstOrDefaultAsync(b => b.ChatId == req.ChatId && b.UserId == targetUser.Id);
        if (existingBan is not null)
            db.ChatBans.Remove(existingBan);

        db.ChatMembers.Add(member);
        await db.SaveChangesAsync();

        var visibleOnlineIds = await GetVisibleOnlineUserIdsAsync(db, requesterId, [targetUser.Id], onlineUserIds);
        var memberDto = new GroupMemberDto(
            targetUser.Id,
            targetUser.Username,
            member.JoinedAtUtc,
            member.Role,
            visibleOnlineIds.Contains(targetUser.Id),
            targetUser.AvatarVersion,
            UserPresence.Of(targetUser.Id));
        return new AddMemberResult(
            new AddGroupMemberResponseDto(true, null, memberDto),
            targetUser.Id,
            chat.Title,
            chat.IsStudyGroup,
            chat.IsChannel);
    }

    public async Task<GetGroupMembersResponseDto> GetGroupMembersAsync(int requesterId, int chatId, IReadOnlySet<int> onlineUserIds)
    {
        await using var db = new AppDbContext();

        bool isMember = await db.ChatMembers
            .AnyAsync(cm => cm.ChatId == chatId && cm.UserId == requesterId);
        if (!isMember)
            return new GetGroupMembersResponseDto(false, "Access denied.");

        var rawMembers = await db.ChatMembers
            .Where(cm => cm.ChatId == chatId)
            .OrderByDescending(cm => cm.Role == "Admin")
            .ThenBy(cm => cm.JoinedAtUtc)
            .Select(cm => new
            {
                cm.UserId,
                cm.User.Username,
                cm.JoinedAtUtc,
                cm.Role,
                cm.User.AvatarVersion
            })
            .ToListAsync();

        var visibleOnlineIds = await GetVisibleOnlineUserIdsAsync(
            db,
            requesterId,
            rawMembers.Select(m => m.UserId),
            onlineUserIds);

        var members = rawMembers
            .Select(m => new GroupMemberDto(
                m.UserId,
                m.Username,
                m.JoinedAtUtc,
                m.Role,
                visibleOnlineIds.Contains(m.UserId),
                m.AvatarVersion,
                UserPresence.Of(m.UserId)))
            .ToList();

        return new GetGroupMembersResponseDto(true, null, members);
    }

    public async Task<SetChatPinResponseDto> SetChatPinAsync(int userId, SetChatPinRequestDto req)
    {
        await using var db = new AppDbContext();

        var member = await db.ChatMembers
            .FirstOrDefaultAsync(cm => cm.ChatId == req.ChatId && cm.UserId == userId);

        const int maxPinnedChats = 15;

        if (member is null)
            return new SetChatPinResponseDto(false, "You are not a member of this chat.");

        if (req.IsPinned && !member.IsPinned)
        {
            var pinnedCount = await db.ChatMembers
                .CountAsync(cm => cm.UserId == userId && cm.IsPinned && cm.ChatId != req.ChatId);

            if (pinnedCount >= maxPinnedChats)
                return new SetChatPinResponseDto(false, $"You can pin up to {maxPinnedChats} chats.");
        }

        member.IsPinned = req.IsPinned;
        member.PinnedAtUtc = req.IsPinned ? (member.PinnedAtUtc ?? DateTime.UtcNow) : null;

        await db.SaveChangesAsync();

        return new SetChatPinResponseDto(true, null, member.ChatId, member.IsPinned, member.PinnedAtUtc);
    }

    public async Task<SetChatMuteResponseDto> SetChatMuteAsync(int userId, SetChatMuteRequestDto req)
    {
        await using var db = new AppDbContext();

        var member = await db.ChatMembers
            .FirstOrDefaultAsync(cm => cm.ChatId == req.ChatId && cm.UserId == userId);

        if (member is null)
            return new SetChatMuteResponseDto(false, "You are not a member of this chat.");

        member.IsMuted = req.IsMuted;

        await db.SaveChangesAsync();

        return new SetChatMuteResponseDto(true, null, member.ChatId, member.IsMuted);
    }

    public async Task<ChatResult<GroupRenameResult>> RenameGroupAsync(int userId, RenameGroupRequestDto req)
    {
        var title = req.Title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(title))
            return new(null, "Group name cannot be empty.");

        if (title.Length > 60)
            return new(null, "Group name is too long (max 60).");

        await using var db = new AppDbContext();

        var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == req.ChatId);
        if (chat is null)
            return new(null, "Chat not found.");

        if (!chat.IsGroup)
            return new(null, "Only group chats can be renamed.");

        var members = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .ToListAsync();
        var requester = members.FirstOrDefault(cm => cm.UserId == userId);
        if (requester is null)
            return new(null, "Access denied.");
        if (!string.Equals(requester.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            return new(null, "Only group admins can rename the group.");

        var memberIds = members.Select(cm => cm.UserId).ToArray();
        chat.Title = title;
        await db.SaveChangesAsync();

        var dto = new GroupRenamedDto(chat.Id, title);
        return new(new GroupRenameResult(dto, memberIds), null);
    }

    public async Task<ChatResult<ChatDeleteResult>> DeleteChatAsync(int userId, DeleteChatRequestDto req)
    {
        await using var db = new AppDbContext();

        var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == req.ChatId);
        if (chat is null)
            return new(null, "Chat not found.");

        var members = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .ToListAsync();

        var requester = members.FirstOrDefault(m => m.UserId == userId);
        if (requester is null)
            return new(null, "Access denied.");
        if (chat.IsGroup && !string.Equals(requester.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            return new(null, "Only group admins can delete the group.");

        var memberIds = members.Select(m => m.UserId).ToArray();
        var messages = await db.Messages
            .Where(m => m.ChatId == req.ChatId)
            .ToListAsync();

        db.Messages.RemoveRange(messages);
        db.ChatMembers.RemoveRange(members);
        db.Chats.Remove(chat);
        await db.SaveChangesAsync();

        var dto = new ChatDeletedDto(chat.Id);
        return new(new ChatDeleteResult(dto, memberIds), null);
    }

    public record LeaveGroupResult(int ChatId, bool GroupDeleted, int? NewAdminUserId);
    public record RemoveGroupMemberResult(int ChatId, int RemovedUserId);

    public record LeaveGroupServiceResult(LeaveGroupResult? Value, string? Error)
    {
        public bool Success => Error is null && Value is not null;
    }

    public async Task<LeaveGroupServiceResult> LeaveGroupAsync(int userId, LeaveGroupRequestDto req)
    {
        await using var db = new AppDbContext();

        var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == req.ChatId);
        if (chat is null)
            return new(null, "Chat not found.");

        if (!chat.IsGroup)
            return new(null, "You can only leave group chats.");

        var members = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .OrderBy(cm => cm.JoinedAtUtc)
            .ToListAsync();

        var requester = members.FirstOrDefault(cm => cm.UserId == userId);
        if (requester is null)
            return new(null, "You are not a member of this group.");

        var wasAdmin = string.Equals(requester.Role, "Admin", StringComparison.OrdinalIgnoreCase);

        db.ChatMembers.Remove(requester);

        var remaining = members.Where(cm => cm.UserId != userId).ToList();
        int? newAdminUserId = null;
        var groupDeleted = false;

        if (remaining.Count == 0)
        {
            var messages = await db.Messages
                .Where(m => m.ChatId == req.ChatId)
                .ToListAsync();

            db.Messages.RemoveRange(messages);
            db.Chats.Remove(chat);
            groupDeleted = true;
        }
        else if (wasAdmin && !remaining.Any(cm => string.Equals(cm.Role, "Admin", StringComparison.OrdinalIgnoreCase)))
        {
            var nextAdmin = remaining[0]; // самый ранний участник по JoinedAtUtc
            nextAdmin.Role = "Admin";
            newAdminUserId = nextAdmin.UserId;
        }

        await db.SaveChangesAsync();

        return new(new LeaveGroupResult(req.ChatId, groupDeleted, newAdminUserId), null);
    }

    public async Task<ChatResult<RemoveGroupMemberResult>> RemoveGroupMemberAsync(int userId, RemoveGroupMemberRequestDto req)
    {
        await using var db = new AppDbContext();

        var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == req.ChatId);
        if (chat is null)
            return new(null, "Chat not found.");

        if (!chat.IsGroup)
            return new(null, "You can only remove members from group chats.");

        var requester = await db.ChatMembers
            .FirstOrDefaultAsync(cm => cm.ChatId == req.ChatId && cm.UserId == userId);

        if (requester is null)
            return new(null, "You are not a member of this group.");

        if (!string.Equals(requester.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            return new(null, "Only group admins can remove members.");

        if (req.TargetUserId == userId)
            return new(null, "Use Leave group to remove yourself.");

        var target = await db.ChatMembers
            .FirstOrDefaultAsync(cm => cm.ChatId == req.ChatId && cm.UserId == req.TargetUserId);

        if (target is null)
            return new(null, "Member not found in this group.");

        if (string.Equals(target.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            return new(null, "Cannot remove another admin.");

        db.ChatMembers.Remove(target);

        if (chat.IsChannel)
        {
            bool alreadyBanned = await db.ChatBans
                .AnyAsync(b => b.ChatId == req.ChatId && b.UserId == req.TargetUserId);
            if (!alreadyBanned)
            {
                db.ChatBans.Add(new ChatBan
                {
                    ChatId = req.ChatId,
                    UserId = req.TargetUserId,
                    BannedAtUtc = DateTime.UtcNow
                });
            }
        }

        await db.SaveChangesAsync();

        return new(new RemoveGroupMemberResult(req.ChatId, req.TargetUserId), null);
    }

    public record UpdateMemberRoleResult(MemberRoleUpdatedDto Dto, int[] MemberIds);

    public async Task<ChatResult<UpdateMemberRoleResult>> UpdateMemberRoleAsync(int userId, UpdateMemberRoleRequestDto req)
    {
        var newRole = string.Equals(req.Role?.Trim(), "Admin", StringComparison.OrdinalIgnoreCase)
            ? "Admin"
            : "Member";

        await using var db = new AppDbContext();

        var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == req.ChatId);
        if (chat is null)
            return new(null, "Chat not found.");

        if (!chat.IsGroup)
            return new(null, "Roles can only be changed in group chats.");

        var members = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .ToListAsync();

        var requester = members.FirstOrDefault(cm => cm.UserId == userId);
        if (requester is null)
            return new(null, "You are not a member of this group.");

        if (!string.Equals(requester.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            return new(null, "Only group admins can change member roles.");

        if (req.TargetUserId == userId)
            return new(null, "You cannot change your own role.");

        var target = members.FirstOrDefault(cm => cm.UserId == req.TargetUserId);
        if (target is null)
            return new(null, "Member not found in this group.");

        if (string.Equals(target.Role, "Admin", StringComparison.OrdinalIgnoreCase) && newRole != "Admin")
            return new(null, "Cannot demote another admin.");

        if (string.Equals(target.Role, newRole, StringComparison.OrdinalIgnoreCase))
            return new(null, "Member already has this role.");

        target.Role = newRole;
        await db.SaveChangesAsync();

        var memberIds = members.Select(m => m.UserId).ToArray();
        var dto = new MemberRoleUpdatedDto(req.ChatId, req.TargetUserId, newRole);
        return new(new UpdateMemberRoleResult(dto, memberIds), null);
    }

    public async Task<(string Username, int[] RecipientIds)?> GetTypingTargetsAsync(int chatId, int userId)
    {
        await using var db = new AppDbContext();

        var chatInfo = await db.Chats
            .Where(c => c.Id == chatId)
            .Select(c => new { c.IsGroup })
            .FirstOrDefaultAsync();
        if (chatInfo is null)
            return null;

        var memberIds = await db.ChatMembers
            .Where(cm => cm.ChatId == chatId)
            .Select(cm => cm.UserId)
            .ToListAsync();

        if (!memberIds.Contains(userId))
            return null;

        var username = await db.Users
            .Where(u => u.Id == userId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync();

        if (string.IsNullOrWhiteSpace(username))
            return null;

        var recipients = memberIds.Where(id => id != userId).ToArray();
        if (!chatInfo.IsGroup && recipients.Length == 1)
        {
            int otherId = recipients[0];
            bool blockedEitherWay = await db.BlockedUsers.AnyAsync(b =>
                (b.BlockerUserId == userId && b.BlockedUserId == otherId) ||
                (b.BlockerUserId == otherId && b.BlockedUserId == userId));
            if (blockedEitherWay)
                return (username, []);
        }

        return (username, recipients);
    }

    public async Task<GetContactsResponseDto> GetContactsAsync(int userId, IReadOnlySet<int> onlineUserIds)
    {
        await using var db = new AppDbContext();

        var blockedByMeIds = await GetBlockedByMeIdsAsync(db, userId);

        var raw = (await db.Contacts
            .Where(uc => uc.UserId == userId)
            .Select(uc => new
            {
                uc.ContactUserId,
                uc.ContactUser.Username,
                uc.AddedAtUtc,
                uc.ContactUser.AvatarVersion
            })
            .ToListAsync())
            .Where(c => !blockedByMeIds.Contains(c.ContactUserId))
            .ToList();

        var visibleOnlineIds = await GetVisibleOnlineUserIdsAsync(
            db,
            userId,
            raw.Select(c => c.ContactUserId),
            onlineUserIds);

        var contacts = raw
            .Select(c => new ContactDto(
                c.ContactUserId,
                c.Username,
                c.AddedAtUtc,
                visibleOnlineIds.Contains(c.ContactUserId),
                c.AvatarVersion,
                UserPresence.Of(c.ContactUserId)))
            .OrderByDescending(c => c.IsOnline)
            .ThenBy(c => c.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new GetContactsResponseDto(true, null, contacts);
    }

    public async Task<AddContactResponseDto> AddContactAsync(int userId, AddContactRequestDto req, IReadOnlySet<int> onlineUserIds)
    {
        var login = req.Username?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(login))
            return new AddContactResponseDto(false, "Enter a username.");

        await using var db = new AppDbContext();

        var loginLower = login.ToLower();
        var target = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == loginLower);
        if (target is null)
            return new AddContactResponseDto(false, $"User '{login}' not found.");

        if (target.Id == userId)
            return new AddContactResponseDto(false, "You cannot add yourself to contacts.");

        if (await IsBlockedAsync(db, userId, target.Id))
            return new AddContactResponseDto(false, "You have blocked this user. Unblock them first.");

        if (await IsBlockedAsync(db, target.Id, userId))
            return new AddContactResponseDto(false, "You cannot add this user to contacts.");

        if (!target.AllowSearchByUsername)
            return new AddContactResponseDto(false, "This user does not allow finding them by username.");

        bool exists = await db.Contacts
            .AnyAsync(uc => uc.UserId == userId && uc.ContactUserId == target.Id);
        if (exists)
            return new AddContactResponseDto(false, $"'{target.Username}' is already in your contacts.");

        var contact = new UserContact
        {
            UserId = userId,
            ContactUserId = target.Id,
            AddedAtUtc = DateTime.UtcNow
        };

        db.Contacts.Add(contact);
        await db.SaveChangesAsync();

        var visibleOnlineIds = await GetVisibleOnlineUserIdsAsync(db, userId, [target.Id], onlineUserIds);
        var dto = new ContactDto(target.Id, target.Username, contact.AddedAtUtc, visibleOnlineIds.Contains(target.Id), target.AvatarVersion, UserPresence.Of(target.Id));
        return new AddContactResponseDto(true, null, dto);
    }

    public async Task<RemoveContactResponseDto> RemoveContactAsync(int userId, RemoveContactRequestDto req)
    {
        await using var db = new AppDbContext();

        var contact = await db.Contacts
            .FirstOrDefaultAsync(uc => uc.UserId == userId && uc.ContactUserId == req.ContactUserId);

        if (contact is null)
            return new RemoveContactResponseDto(false, "Contact not found.");

        db.Contacts.Remove(contact);
        await db.SaveChangesAsync();

        return new RemoveContactResponseDto(true, null, req.ContactUserId);
    }

    public async Task<UpdateUsernameResult> UpdateUsernameAsync(int userId, UpdateUsernameRequestDto req)
    {
        var newUsername = req.NewUsername?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(newUsername))
            return new(new UpdateUsernameResponseDto(false, "Username cannot be empty."));
    
        if (newUsername.Length < 3 || newUsername.Length > 32)
            return new(new UpdateUsernameResponseDto(false, "Username must be between 3 and 32 characters."));
    
        if (newUsername.Any(char.IsWhiteSpace))
            return new(new UpdateUsernameResponseDto(false, "Username cannot contain spaces."));
    
        await using var db = new AppDbContext();
    
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return new(new UpdateUsernameResponseDto(false, "User not found."));
    
        if (string.Equals(user.Username, newUsername, StringComparison.Ordinal))
            return new(new UpdateUsernameResponseDto(true, null, user.Username));
    
        var newLower = newUsername.ToLower();
        bool isTaken = await db.Users.AnyAsync(u => u.Id != userId && u.Username.ToLower() == newLower);
        if (isTaken)
            return new(new UpdateUsernameResponseDto(false, $"Username '{newUsername}' is already taken."));
    
        string oldUsername = user.Username;
        user.Username = newUsername;
        await db.SaveChangesAsync();
    
        return new(
            new UpdateUsernameResponseDto(true, null, newUsername),
            new UserUsernameChangedDto(userId, oldUsername, newUsername));
    }
    private const int MaxAvatarSizeBytes = 512 * 1024;

    public async Task<UploadAvatarResponseDto> UploadAvatarAsync(int userId, UploadAvatarRequestDto req)
    {
        if (string.IsNullOrWhiteSpace(req.Base64Data))
            return new UploadAvatarResponseDto(false, "Avatar data is empty.");

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(req.Base64Data);
        }
        catch
        {
            return new UploadAvatarResponseDto(false, "Corrupted image data.");
        }

        if (bytes.Length == 0)
            return new UploadAvatarResponseDto(false, "Avatar data is empty.");

        if (bytes.Length > MaxAvatarSizeBytes)
            return new UploadAvatarResponseDto(false, "Avatar size cannot exceed 512 KB.");

        await using var db = new AppDbContext();
        var user = await db.Users.FindAsync(userId);
        if (user is null)
            return new UploadAvatarResponseDto(false, "User not found.");

        user.AvatarData = bytes;
        user.AvatarVersion++;
        await db.SaveChangesAsync();

        return new UploadAvatarResponseDto(true, null, user.AvatarVersion);
    }

    public async Task<DeleteAvatarResponseDto> DeleteAvatarAsync(int userId)
    {
        await using var db = new AppDbContext();
        var user = await db.Users.FindAsync(userId);
        if (user is null)
            return new DeleteAvatarResponseDto(false, "User not found.");

        user.AvatarData = null;
        user.AvatarVersion = 0;
        await db.SaveChangesAsync();

        return new DeleteAvatarResponseDto(true);
    }

    public async Task<GetAvatarResponseDto> GetAvatarAsync(GetAvatarRequestDto req)
    {
        await using var db = new AppDbContext();
        var user = await db.Users
            .Where(u => u.Id == req.UserId)
            .Select(u => new { u.Id, u.AvatarVersion, u.AvatarData })
            .FirstOrDefaultAsync();

        if (user is null)
            return new GetAvatarResponseDto(false, "User not found.");

        if (user.AvatarVersion == 0 || user.AvatarData is null || user.AvatarData.Length == 0)
            return new GetAvatarResponseDto(true, null, user.Id, 0, null);

        return new GetAvatarResponseDto(
            true,
            null,
            user.Id,
            user.AvatarVersion,
            Convert.ToBase64String(user.AvatarData));
    }

    private static readonly HashSet<string> AllowedReactionEmojis = new(StringComparer.Ordinal)
    {
        "❤️", "👍", "👎", "🔥", "😂", "😮", "😢"
    };

    private static string NormalizeReactionEmoji(string? emoji)
    {
        var trimmed = emoji?.Trim() ?? string.Empty;
        return trimmed == "❤" ? "❤️" : trimmed;
    }

    public async Task<ChatResult<MessagePinnedResult>> PinMessageAsync(int userId, PinMessageRequestDto req)
    {
        await using var db = new AppDbContext();

        var memberIds = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .Select(cm => cm.UserId)
            .ToArrayAsync();

        if (!memberIds.Contains(userId))
            return new(null, "Access denied.");

        var chat = await db.Chats.FirstOrDefaultAsync(c => c.Id == req.ChatId);
        if (chat is null)
            return new(null, "Chat not found.");

        var channelError = await CheckChannelPostPermissionAsync(db, req.ChatId, userId);
        if (channelError is not null)
            return new(null, "Only channel admins can pin messages.");

        if (chat.PinnedMessageId.HasValue)
        {
            bool legacyExists = await db.ChatPinnedMessages
                .AnyAsync(p => p.ChatId == req.ChatId && p.MessageId == chat.PinnedMessageId.Value);
            if (!legacyExists)
            {
                bool legacyMsgValid = await db.Messages
                    .AnyAsync(m => m.Id == chat.PinnedMessageId.Value && m.ChatId == req.ChatId && !m.IsDeleted);
                if (legacyMsgValid)
                {
                    db.ChatPinnedMessages.Add(new ChatPinnedMessage
                    {
                        ChatId = req.ChatId,
                        MessageId = chat.PinnedMessageId.Value,
                        PinnedByUserId = userId,
                        PinnedAtUtc = DateTime.UtcNow.AddSeconds(-1)
                    });
                    await db.SaveChangesAsync();
                }
            }
        }

        if (req.MessageId.HasValue && req.MessageId.Value > 0)
        {
            int targetId = req.MessageId.Value;
            if (req.IsPinned)
            {
                bool msgExists = await db.Messages
                    .AnyAsync(m => m.Id == targetId && m.ChatId == req.ChatId && !m.IsDeleted);
                if (!msgExists)
                    return new(null, "Message not found.");

                var existingPin = await db.ChatPinnedMessages
                    .FirstOrDefaultAsync(p => p.ChatId == req.ChatId && p.MessageId == targetId);
                if (existingPin is null)
                {
                    db.ChatPinnedMessages.Add(new ChatPinnedMessage
                    {
                        ChatId = req.ChatId,
                        MessageId = targetId,
                        PinnedByUserId = userId,
                        PinnedAtUtc = DateTime.UtcNow
                    });
                }
                else
                {
                    existingPin.PinnedAtUtc = DateTime.UtcNow;
                }
            }
            else
            {
                var existingPin = await db.ChatPinnedMessages
                    .FirstOrDefaultAsync(p => p.ChatId == req.ChatId && p.MessageId == targetId);
                if (existingPin is not null)
                    db.ChatPinnedMessages.Remove(existingPin);
            }
        }
        else
        {
            var allPins = await db.ChatPinnedMessages
                .Where(p => p.ChatId == req.ChatId)
                .ToListAsync();
            if (allPins.Count > 0)
                db.ChatPinnedMessages.RemoveRange(allPins);
        }

        await db.SaveChangesAsync();

        var rawPins = await db.ChatPinnedMessages
            .Where(p => p.ChatId == req.ChatId && !p.Message.IsDeleted)
            .OrderByDescending(p => p.PinnedAtUtc)
            .ThenByDescending(p => p.MessageId)
            .Select(p => new
            {
                p.MessageId,
                Sender = p.Message.Sender.Username,
                p.Message.Content,
                p.Message.AttachmentName,
                p.Message.IsMedia,
                p.PinnedAtUtc
            })
            .ToListAsync();

        var pinnedList = rawPins
            .Select(p => new PinnedMessageDto(
                p.MessageId,
                p.Sender,
                BuildMessagePreview(p.Content, p.AttachmentName, p.IsMedia),
                p.PinnedAtUtc))
            .ToList();

        var latest = pinnedList.FirstOrDefault();
        chat.PinnedMessageId = latest?.MessageId;
        await db.SaveChangesAsync();

        var dto = new MessagePinnedDto(
            req.ChatId,
            latest?.MessageId,
            latest?.Sender,
            latest?.Preview,
            pinnedList);

        return new(new MessagePinnedResult(dto, memberIds), null);
    }

    public async Task<ChatResult<MessageReactionsResult>> ToggleReactionAsync(int userId, ToggleReactionRequestDto req)
    {
        var emoji = NormalizeReactionEmoji(req.Emoji);
        if (!AllowedReactionEmojis.Contains(emoji))
            return new(null, "Unsupported reaction emoji.");

        await using var db = new AppDbContext();

        var memberIds = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .Select(cm => cm.UserId)
            .ToArrayAsync();

        if (!memberIds.Contains(userId))
            return new(null, "Access denied.");

        bool msgExists = await db.Messages
            .AnyAsync(m => m.Id == req.MessageId && m.ChatId == req.ChatId && !m.IsDeleted);
        if (!msgExists)
            return new(null, "Message not found.");

        var userReactions = await db.MessageReactions
            .Where(r => r.MessageId == req.MessageId && r.UserId == userId)
            .ToListAsync();

        bool alreadyHasSame = userReactions.Any(r => r.Emoji == emoji);
        if (userReactions.Count > 0)
            db.MessageReactions.RemoveRange(userReactions);

        if (!alreadyHasSame)
        {
            db.MessageReactions.Add(new MessageReaction
            {
                MessageId = req.MessageId,
                UserId = userId,
                Emoji = emoji,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync();

        var rawReactions = await db.MessageReactions
            .Where(r => r.MessageId == req.MessageId)
            .OrderBy(r => r.CreatedAtUtc)
            .Select(r => new { r.Emoji, Username = r.User.Username })
            .ToListAsync();

        var reactions = rawReactions
            .GroupBy(r => r.Emoji)
            .Select(g => new ReactionSummaryDto(
                g.Key,
                g.Count(),
                g.Select(x => x.Username).ToList()))
            .ToList();

        var dto = new MessageReactionsUpdatedDto(req.ChatId, req.MessageId, reactions);
        return new(new MessageReactionsResult(dto, memberIds), null);
    }

    public async Task<ChatResult<NewMessageResult>> ForwardMessageAsync(int userId, string username, ForwardMessageRequestDto req)
    {
        await using var db = new AppDbContext();

        bool isSourceMember = await db.ChatMembers
            .AnyAsync(cm => cm.ChatId == req.SourceChatId && cm.UserId == userId);
        if (!isSourceMember)
            return new(null, "Access denied to source chat.");

        var targetMemberIds = await db.ChatMembers
            .Where(cm => cm.ChatId == req.TargetChatId)
            .Select(cm => cm.UserId)
            .ToArrayAsync();
        if (!targetMemberIds.Contains(userId))
            return new(null, "Access denied to target chat.");
        
        var channelError = await CheckChannelPostPermissionAsync(db, req.TargetChatId, userId);
        if (channelError is not null)
            return new(null, channelError);

        var (recipients, blockError) = await ResolveMessageDeliveryRecipientsAsync(db, req.TargetChatId, userId, targetMemberIds);
        if (blockError is not null)
            return new(null, blockError);

        var source = await db.Messages
            .Where(m => m.Id == req.MessageId && m.ChatId == req.SourceChatId && !m.IsDeleted)
            .Select(m => new
            {
                Sender = m.Sender.Username,
                m.Content,
                m.AttachmentName,
                m.AttachmentStoredName,
                m.AttachmentSize,
                m.IsMedia,
                m.ForwardedFromSender
            })
            .FirstOrDefaultAsync();

        if (source is null)
            return new(null, "Message not found.");

        var originalSender = string.IsNullOrWhiteSpace(source.ForwardedFromSender)
            ? source.Sender
            : source.ForwardedFromSender;

        var message = new Message
        {
            ChatId = req.TargetChatId,
            SenderId = userId,
            Content = source.Content,
            SentAtUtc = DateTime.UtcNow,
            AttachmentName = source.AttachmentName,
            AttachmentStoredName = source.AttachmentStoredName,
            AttachmentSize = source.AttachmentSize,
            IsMedia = source.IsMedia,
            ForwardedFromSender = originalSender
        };

        db.Messages.Add(message);
        await db.SaveChangesAsync();

        var dto = new NewMessageDto(
            message.ChatId,
            username,
            message.Content,
            message.SentAtUtc,
            message.Id,
            null,
            false,
            message.AttachmentName,
            message.AttachmentSize,
            message.IsMedia,
            ForwardedFromSender: message.ForwardedFromSender);

        return new(new NewMessageResult(dto, recipients), null);
    }
    public async Task<GetUserProfileResponseDto> GetUserProfileAsync(
        int requesterId,
        GetUserProfileRequestDto req,
        IReadOnlySet<int> onlineUserIds)
    {
        if (req.UserId <= 0)
            return new GetUserProfileResponseDto(false, "Invalid user ID.");

        await using var db = new AppDbContext();

        var user = await db.Users
            .Where(u => u.Id == req.UserId)
            .Select(u => new
            {
                u.Id,
                u.Username,
                u.DisplayName,
                u.Description,
                u.Role,
                u.University,
                u.StudyGroup,
                u.CreatedAtUtc,
                u.AvatarVersion
            })
            .FirstOrDefaultAsync();

        if (user is null)
            return new GetUserProfileResponseDto(false, "User not found.");

        var visibleOnlineIds = await GetVisibleOnlineUserIdsAsync(
            db,
            requesterId,
            [user.Id],
            onlineUserIds);

        bool isOnline = visibleOnlineIds.Contains(user.Id);
        bool isContact = await db.Contacts
            .AnyAsync(c => c.UserId == requesterId && c.ContactUserId == user.Id);
        bool isBlockedByMe = await IsBlockedAsync(db, requesterId, user.Id);

        var profile = new UserProfileDto(
            user.Id,
            user.Username,
            user.DisplayName,
            user.Description,
            user.Role,
            user.University,
            user.StudyGroup,
            user.CreatedAtUtc,
            user.AvatarVersion,
            isOnline,
            UserPresence.Of(user.Id),
            isContact,
            isBlockedByMe);

        return new GetUserProfileResponseDto(true, null, profile);
    }

    public async Task<GetCommentsResponseDto> GetCommentsAsync(int userId, GetCommentsRequestDto req)
    {
        await using var db = new AppDbContext();

        bool isMember = await db.ChatMembers
            .AnyAsync(cm => cm.ChatId == req.ChatId && cm.UserId == userId);
        if (!isMember)
            return new GetCommentsResponseDto(false, "Access denied.");

        var chat = await db.Chats
            .Where(c => c.Id == req.ChatId)
            .Select(c => new { c.IsChannel, c.CommentsEnabled })
            .FirstOrDefaultAsync();

        if (chat is null || !chat.IsChannel)
            return new GetCommentsResponseDto(false, "Comments are only available in channels.");

        if (!chat.CommentsEnabled)
            return new GetCommentsResponseDto(false, "Comments are disabled in this channel.");

        bool msgExists = await db.Messages
            .AnyAsync(m => m.Id == req.MessageId && m.ChatId == req.ChatId && !m.IsDeleted);
        if (!msgExists)
            return new GetCommentsResponseDto(false, "Message not found.");

        var comments = await db.MessageComments
            .Where(c => c.MessageId == req.MessageId && c.ChatId == req.ChatId)
            .OrderBy(c => c.SentAtUtc)
            .Select(c => new MessageCommentDto(
                c.Id,
                c.MessageId,
                c.ChatId,
                c.SenderId,
                c.Sender.Username,
                c.Text,
                c.SentAtUtc))
            .ToListAsync();

        return new GetCommentsResponseDto(true, null, req.ChatId, req.MessageId, comments);
    }

    public async Task<ChatResult<CommentAddedResult>> AddCommentAsync(int userId, AddCommentRequestDto req)
    {
        var text = (req.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text))
            return new(null, "Comment cannot be empty.");
        if (text.Length > 2000)
            return new(null, "Comment is too long (max 2000 characters).");

        await using var db = new AppDbContext();

        var memberIds = await db.ChatMembers
            .Where(cm => cm.ChatId == req.ChatId)
            .Select(cm => cm.UserId)
            .ToArrayAsync();

        if (!memberIds.Contains(userId))
            return new(null, "Access denied.");

        var chat = await db.Chats
            .Where(c => c.Id == req.ChatId)
            .Select(c => new { c.IsChannel, c.CommentsEnabled })
            .FirstOrDefaultAsync();

        if (chat is null || !chat.IsChannel)
            return new(null, "Comments are only available in channels.");
        if (!chat.CommentsEnabled)
            return new(null, "Comments are disabled in this channel.");

        bool msgExists = await db.Messages
            .AnyAsync(m => m.Id == req.MessageId && m.ChatId == req.ChatId && !m.IsDeleted);
        if (!msgExists)
            return new(null, "Message not found.");

        var senderUsername = await db.Users
            .Where(u => u.Id == userId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync();

        if (string.IsNullOrEmpty(senderUsername))
            return new(null, "User not found.");

        var entity = new MessageComment
        {
            MessageId = req.MessageId,
            ChatId = req.ChatId,
            SenderId = userId,
            Text = text,
            SentAtUtc = DateTime.UtcNow
        };

        db.MessageComments.Add(entity);
        await db.SaveChangesAsync();

        int count = await db.MessageComments.CountAsync(c => c.MessageId == req.MessageId);
        var commentDto = new MessageCommentDto(
            entity.Id,
            entity.MessageId,
            entity.ChatId,
            entity.SenderId,
            senderUsername,
            entity.Text,
            entity.SentAtUtc);

        var addedDto = new CommentAddedDto(req.ChatId, req.MessageId, commentDto, count);
        return new(new CommentAddedResult(addedDto, memberIds), null);
    }

    public async Task<SearchChannelsResponseDto> SearchPublicChannelsAsync(int userId, SearchChannelsRequestDto req)
    {
        var queryText = (req.Query ?? string.Empty).Trim().ToLowerInvariant();
        await using var db = new AppDbContext();

        var myChatIds = await db.ChatMembers
            .Where(cm => cm.UserId == userId)
            .Select(cm => cm.ChatId)
            .ToHashSetAsync();

        var bannedChatIds = await db.ChatBans
            .Where(b => b.UserId == userId)
            .Select(b => b.ChatId)
            .ToHashSetAsync();

        var rawChannels = await db.Chats
            .Where(c => c.IsChannel && c.IsPublic)
            .Select(c => new
            {
                c.Id,
                Title = c.Title ?? "Channel",
                c.CommentsEnabled,
                SubscribersCount = c.Members.Count
            })
            .ToListAsync();

        var filtered = rawChannels
            .Where(c => !bannedChatIds.Contains(c.Id)
                     && (string.IsNullOrEmpty(queryText) || c.Title.ToLowerInvariant().Contains(queryText)))
            .OrderByDescending(c => c.SubscribersCount)
            .ThenBy(c => c.Title, StringComparer.OrdinalIgnoreCase)
            .Select(c => new PublicChannelDto(
                c.Id,
                c.Title,
                c.SubscribersCount,
                myChatIds.Contains(c.Id),
                c.CommentsEnabled))
            .ToList();

        return new SearchChannelsResponseDto(true, null, filtered);
    }

    public async Task<SubscribeChannelResponseDto> SubscribeChannelAsync(int userId, SubscribeChannelRequestDto req)
    {
        await using var db = new AppDbContext();

        var chat = await db.Chats
            .FirstOrDefaultAsync(c => c.Id == req.ChatId && c.IsChannel);

        if (chat is null)
            return new SubscribeChannelResponseDto(false, "Channel not found.");

        if (!chat.IsPublic)
            return new SubscribeChannelResponseDto(false, "This channel is private.");

        bool isBanned = await db.ChatBans
            .AnyAsync(b => b.ChatId == req.ChatId && b.UserId == userId);
        if (isBanned)
            return new SubscribeChannelResponseDto(false, "You were removed from this channel by an admin.");

        var existing = await db.ChatMembers
            .FirstOrDefaultAsync(cm => cm.ChatId == req.ChatId && cm.UserId == userId);

        if (existing is null)
        {
            db.ChatMembers.Add(new ChatMember
            {
                ChatId = req.ChatId,
                UserId = userId,
                Role = "Member",
                JoinedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var lastMsgAt = await db.Messages
            .Where(m => m.ChatId == req.ChatId && !m.IsDeleted && m.ThreadRootMessageId == null)
            .OrderByDescending(m => m.SentAtUtc)
            .Select(m => (DateTime?)m.SentAtUtc)
            .FirstOrDefaultAsync();

        var chatDto = new ChatDto(
            Id: chat.Id,
            Title: chat.Title ?? "Channel",
            IsGroup: true,
            IsStudyGroup: false,
            Role: existing?.Role ?? "Member",
            IsChannel: true,
            LastMessageAtUtc: lastMsgAt,
            CommentsEnabled: chat.CommentsEnabled,
            IsPublic: chat.IsPublic);

        return new SubscribeChannelResponseDto(true, null, chatDto);
    }
}

public sealed record MessagePinnedResult(MessagePinnedDto Dto, int[] MemberIds);
public sealed record MessageReactionsResult(MessageReactionsUpdatedDto Dto, int[] MemberIds);
public sealed record CommentAddedResult(CommentAddedDto Dto, int[] MemberIds);
