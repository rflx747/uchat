using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public partial class ChatService
{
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
    
}
