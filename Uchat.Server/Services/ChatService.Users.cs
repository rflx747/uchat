using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public partial class ChatService
{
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

}
