using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public class ChatService
{
    public async Task<CreateGroupResponseDto> CreateGroupAsync(int userId, CreateGroupRequestDto req)
    {
        var title = req.Title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(title))
            return new CreateGroupResponseDto(false, "Group name cannot be empty.");

        if (title.Length > 60)
            return new CreateGroupResponseDto(false, "Group name is too long (max 60).");

        await using var db = new AppDbContext();

        var chat = new Chat
        {
            Title = title,
            IsGroup = true,
            IsStudyGroup = req.IsStudyGroup,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.Chats.Add(chat);
        await db.SaveChangesAsync();

        db.ChatMembers.Add(new ChatMember
        {
            ChatId = chat.Id,
            UserId = userId
        });
        await db.SaveChangesAsync();

        var dto = new ChatDto(chat.Id, chat.Title, chat.IsGroup, chat.IsStudyGroup);
        return new CreateGroupResponseDto(true, null, dto);
    }

    public async Task<GetChatsResponseDto> GetUserChatsAsync(int userId)
    {
        await using var db = new AppDbContext();

        var chats = await db.ChatMembers
            .Where(cm => cm.UserId == userId)
            .Join(db.Chats, cm => cm.ChatId, c => c.Id, (_, c) => c)
            .OrderByDescending(c => c.CreatedAtUtc)
            .Select(c => new ChatDto(c.Id, c.Title ?? string.Empty, c.IsGroup, c.IsStudyGroup))
            .ToListAsync();

        return new GetChatsResponseDto(true, null, chats);
    }
}