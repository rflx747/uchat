using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public partial class ChatService
{
    public async Task<GetFilesResponseDto> GetUserFilesAsync(int userId)
    {
        await using var db = new AppDbContext();

        var raw = await db.Messages
            .Where(m => !m.IsDeleted
                        && m.AttachmentStoredName != null
                        && m.Chat.Members.Any(cm => cm.UserId == userId))
            .OrderByDescending(m => m.SentAtUtc)
            .Take(1000)
            .Select(m => new
            {
                m.Id,
                m.ChatId,
                m.Chat.Title,
                m.Chat.IsGroup,
                Sender = m.Sender.Username,
                m.AttachmentName,
                m.AttachmentSize,
                m.IsMedia,
                m.SentAtUtc,
                m.Content,
                OtherUserId = m.Chat.Members
                    .Where(x => x.UserId != userId)
                    .Select(x => x.UserId)
                    .FirstOrDefault()
            })
            .ToListAsync();

        var otherIds = raw
            .Where(r => !r.IsGroup && r.OtherUserId != 0)
            .Select(r => r.OtherUserId)
            .Distinct()
            .ToList();

        var names = await db.Users
            .Where(u => otherIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Username);

        var files = raw.Select(r =>
        {
            string title = r.IsGroup
                ? (r.Title ?? $"Chat #{r.ChatId}")
                : (names.TryGetValue(r.OtherUserId, out var n) ? n : (r.Title ?? $"Chat #{r.ChatId}"));

            return new FileItemDto(
                r.ChatId,
                title,
                r.IsGroup,
                r.Id,
                r.Sender,
                r.AttachmentName ?? "file",
                r.AttachmentSize ?? 0,
                r.IsMedia,
                DateTime.SpecifyKind(r.SentAtUtc, DateTimeKind.Utc),
                string.IsNullOrWhiteSpace(r.Content) ? null : r.Content);
        }).ToList();

        return new GetFilesResponseDto(true, null, files);
    }
}
