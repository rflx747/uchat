using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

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

}
