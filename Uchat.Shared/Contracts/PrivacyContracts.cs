namespace Uchat.Shared.Contracts;

public enum OnlineVisibility
{
    Everyone = 0,
    Contacts = 1,
    Nobody = 2
}

public sealed record BlockedUserDto(
    int UserId,
    string Username,
    DateTime BlockedAtUtc,
    int AvatarVersion = 0);

public sealed record GetPrivacySettingsRequestDto();

public sealed record GetPrivacySettingsResponseDto(
    bool Success,
    string? Error = null,
    OnlineVisibility OnlineVisibility = OnlineVisibility.Everyone,
    bool AllowSearchByUsername = true,
    List<BlockedUserDto>? BlockedUsers = null);

public sealed record UpdatePrivacySettingsRequestDto(
    OnlineVisibility OnlineVisibility,
    bool AllowSearchByUsername);

public sealed record UpdatePrivacySettingsResponseDto(
    bool Success,
    string? Error = null,
    OnlineVisibility OnlineVisibility = OnlineVisibility.Everyone,
    bool AllowSearchByUsername = true);

public sealed record BlockUserRequestDto(
    int TargetUserId = 0,
    string? Username = null);

public sealed record BlockUserResponseDto(
    bool Success,
    string? Error = null,
    BlockedUserDto? BlockedUser = null);

public sealed record UnblockUserRequestDto(int TargetUserId);

public sealed record UnblockUserResponseDto(
    bool Success,
    string? Error = null,
    int TargetUserId = 0);
    