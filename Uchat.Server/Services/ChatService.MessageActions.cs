using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public partial class ChatService
{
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
}
