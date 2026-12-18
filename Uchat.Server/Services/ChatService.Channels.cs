using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public partial class ChatService
{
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
