using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public partial class ChatService
{
    public async Task<GetPrivacySettingsResponseDto> GetPrivacySettingsAsync(int userId)
    {
        await using var db = new AppDbContext();

        var user = await db.Users
            .Where(u => u.Id == userId)
            .Select(u => new { u.OnlineVisibility, u.AllowSearchByUsername })
            .FirstOrDefaultAsync();

        if (user is null)
            return new GetPrivacySettingsResponseDto(false, "User not found.");

        var blocked = await db.BlockedUsers
            .Where(b => b.BlockerUserId == userId)
            .OrderByDescending(b => b.BlockedAtUtc)
            .Select(b => new BlockedUserDto(
                b.BlockedUserId,
                b.Blocked.Username,
                b.BlockedAtUtc,
                b.Blocked.AvatarVersion))
            .ToListAsync();

        return new GetPrivacySettingsResponseDto(
            true,
            null,
            user.OnlineVisibility,
            user.AllowSearchByUsername,
            blocked);
    }

    public async Task<UpdatePrivacySettingsResponseDto> UpdatePrivacySettingsAsync(
        int userId,
        UpdatePrivacySettingsRequestDto req)
    {
        if (!Enum.IsDefined(typeof(OnlineVisibility), req.OnlineVisibility))
            return new UpdatePrivacySettingsResponseDto(false, "Invalid online visibility value.");

        await using var db = new AppDbContext();

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return new UpdatePrivacySettingsResponseDto(false, "User not found.");

        user.OnlineVisibility = req.OnlineVisibility;
        user.AllowSearchByUsername = req.AllowSearchByUsername;
        await db.SaveChangesAsync();

        return new UpdatePrivacySettingsResponseDto(
            true,
            null,
            user.OnlineVisibility,
            user.AllowSearchByUsername);
    }

    public async Task<BlockUserResponseDto> BlockUserAsync(int userId, BlockUserRequestDto req)
    {
        await using var db = new AppDbContext();

        User? target = null;
        if (req.TargetUserId > 0)
        {
            target = await db.Users.FirstOrDefaultAsync(u => u.Id == req.TargetUserId);
        }
        else if (!string.IsNullOrWhiteSpace(req.Username))
        {
            var loginLower = req.Username.Trim().ToLower();
            target = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == loginLower);
        }

        if (target is null)
            return new BlockUserResponseDto(false, "User not found.");

        if (target.Id == userId)
            return new BlockUserResponseDto(false, "You cannot block yourself.");

        bool alreadyBlocked = await db.BlockedUsers
            .AnyAsync(b => b.BlockerUserId == userId && b.BlockedUserId == target.Id);
        if (alreadyBlocked)
            return new BlockUserResponseDto(false, $"'{target.Username}' is already blocked.");

        var block = new BlockedUser
        {
            BlockerUserId = userId,
            BlockedUserId = target.Id,
            BlockedAtUtc = DateTime.UtcNow
        };

        db.BlockedUsers.Add(block);
        await db.SaveChangesAsync();

        return new BlockUserResponseDto(
            true,
            null,
            new BlockedUserDto(target.Id, target.Username, block.BlockedAtUtc, target.AvatarVersion));
    }

    public async Task<(UnblockUserResponseDto Response, string? TargetUsername)> UnblockUserAsync(
        int userId,
        UnblockUserRequestDto req)
    {
        if (req.TargetUserId <= 0)
            return (new UnblockUserResponseDto(false, "Invalid user id."), null);

        await using var db = new AppDbContext();

        var block = await db.BlockedUsers
            .Include(b => b.Blocked)
            .FirstOrDefaultAsync(b => b.BlockerUserId == userId && b.BlockedUserId == req.TargetUserId);

        if (block is null)
            return (new UnblockUserResponseDto(false, "User is not blocked."), null);

        string targetUsername = block.Blocked.Username;
        db.BlockedUsers.Remove(block);
        await db.SaveChangesAsync();

        return (new UnblockUserResponseDto(true, null, req.TargetUserId), targetUsername);
    }

    public async Task<HashSet<int>> GetAllowedOnlineViewersAsync(
        int targetUserId,
        IReadOnlyCollection<int> viewerIds)
    {
        if (viewerIds.Count == 0)
            return [];

        await using var db = new AppDbContext();

        var visibility = await db.Users
            .Where(u => u.Id == targetUserId)
            .Select(u => (OnlineVisibility?)u.OnlineVisibility)
            .FirstOrDefaultAsync();

        if (visibility is null || visibility == OnlineVisibility.Nobody)
            return [];

        var distinctViewers = viewerIds.Where(id => id != targetUserId).Distinct().ToList();
        if (distinctViewers.Count == 0)
            return [];

        var blockedSet = (await db.BlockedUsers
            .Where(b =>
                (b.BlockerUserId == targetUserId && distinctViewers.Contains(b.BlockedUserId)) ||
                (b.BlockedUserId == targetUserId && distinctViewers.Contains(b.BlockerUserId)))
            .Select(b => b.BlockerUserId == targetUserId ? b.BlockedUserId : b.BlockerUserId)
            .ToListAsync())
            .ToHashSet();

        if (visibility == OnlineVisibility.Everyone)
            return distinctViewers.Where(id => !blockedSet.Contains(id)).ToHashSet();

        var targetContactIds = await db.Contacts
            .Where(c => c.UserId == targetUserId && distinctViewers.Contains(c.ContactUserId))
            .Select(c => c.ContactUserId)
            .ToListAsync();

        return targetContactIds.Where(id => !blockedSet.Contains(id)).ToHashSet();
    }

    public async Task<bool> CanViewerSeeTargetOnlineAsync(
        int viewerId,
        int targetId,
        IReadOnlySet<int> onlineUserIds)
    {
        if (!onlineUserIds.Contains(targetId))
            return false;
        if (viewerId == targetId)
            return true;

        await using var db = new AppDbContext();
        var visible = await GetVisibleOnlineUserIdsAsync(db, viewerId, [targetId], onlineUserIds);
        return visible.Contains(targetId);
    }

    private static async Task<HashSet<int>> GetVisibleOnlineUserIdsAsync(
        AppDbContext db,
        int viewerId,
        IEnumerable<int> candidateIds,
        IReadOnlySet<int> onlineUserIds)
    {
        var onlineCandidates = candidateIds
            .Where(id => id > 0 && onlineUserIds.Contains(id))
            .Distinct()
            .ToList();

        var result = new HashSet<int>();
        if (onlineCandidates.Count == 0)
            return result;

        if (onlineCandidates.Contains(viewerId))
            result.Add(viewerId);

        var others = onlineCandidates.Where(id => id != viewerId).ToList();
        if (others.Count == 0)
            return result;

        var blockedSet = (await db.BlockedUsers
            .Where(b =>
                (b.BlockerUserId == viewerId && others.Contains(b.BlockedUserId)) ||
                (b.BlockedUserId == viewerId && others.Contains(b.BlockerUserId)))
            .Select(b => b.BlockerUserId == viewerId ? b.BlockedUserId : b.BlockerUserId)
            .ToListAsync())
            .ToHashSet();

        var visibilities = await db.Users
            .Where(u => others.Contains(u.Id))
            .Select(u => new { u.Id, u.OnlineVisibility })
            .ToListAsync();

        var contactsOnlyIds = visibilities
            .Where(v => !blockedSet.Contains(v.Id) && v.OnlineVisibility == OnlineVisibility.Contacts)
            .Select(v => v.Id)
            .ToList();

        var targetsWhoHaveViewer = contactsOnlyIds.Count == 0
            ? new HashSet<int>()
            : (await db.Contacts
                .Where(c => contactsOnlyIds.Contains(c.UserId) && c.ContactUserId == viewerId)
                .Select(c => c.UserId)
                .ToListAsync())
                .ToHashSet();

        foreach (var v in visibilities)
        {
            if (blockedSet.Contains(v.Id))
                continue;

            if (v.OnlineVisibility == OnlineVisibility.Everyone ||
                (v.OnlineVisibility == OnlineVisibility.Contacts && targetsWhoHaveViewer.Contains(v.Id)))
            {
                result.Add(v.Id);
            }
        }

        return result;
    }

    private static async Task<HashSet<int>> GetBlockedByMeIdsAsync(AppDbContext db, int userId)
    {
        return (await db.BlockedUsers
            .Where(b => b.BlockerUserId == userId)
            .Select(b => b.BlockedUserId)
            .ToListAsync())
            .ToHashSet();
    }

    private static Task<bool> IsBlockedAsync(AppDbContext db, int blockerId, int blockedId) =>
        db.BlockedUsers.AnyAsync(b => b.BlockerUserId == blockerId && b.BlockedUserId == blockedId);

    private static async Task<(int[] Recipients, string? Error)> ResolveMessageDeliveryRecipientsAsync(
        AppDbContext db,
        int chatId,
        int senderId,
        int[] memberIds)
    {
        var isGroup = await db.Chats
            .Where(c => c.Id == chatId)
            .Select(c => c.IsGroup)
            .FirstOrDefaultAsync();

        if (isGroup)
            return (memberIds, null);

        var otherId = memberIds.FirstOrDefault(id => id != senderId);
        if (otherId == 0)
            return (memberIds, null);

        if (await IsBlockedAsync(db, senderId, otherId))
            return ([], "You have blocked this user. Unblock them to send messages.");

        if (await IsBlockedAsync(db, otherId, senderId))
            return ([senderId], null);

        return (memberIds, null);
    }
}