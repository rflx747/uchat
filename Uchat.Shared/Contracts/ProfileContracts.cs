namespace Uchat.Shared.Contracts;

public sealed record ProfileDto(
    string DisplayName = "",
    string Description = "",
    string Role = "",
    string University = "",
    string Group = "");

public sealed record UpdateProfileRequestDto(ProfileDto Profile);

public sealed record UpdateProfileResponseDto(
    bool Success,
    string? ErrorMessage = null,
    ProfileDto? Profile = null);

public sealed record GetUserProfileRequestDto(int UserId);

public sealed record UserProfileDto(
    int UserId,
    string Username,
    string DisplayName,
    string Description,
    string Role,
    string University,
    string StudyGroup,
    DateTime CreatedAtUtc,
    int AvatarVersion,
    bool IsOnline,
    UserStatus Status,
    bool IsContact,
    bool IsBlockedByMe);

public sealed record GetUserProfileResponseDto(
    bool Success,
    string? Error = null,
    UserProfileDto? Profile = null);

public sealed record UserProfileUpdatedDto(int UserId, ProfileDto Profile);
