using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public partial class ChatService
{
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

}
