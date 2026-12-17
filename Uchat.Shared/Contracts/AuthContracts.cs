namespace Uchat.Shared.Contracts;

public sealed record RegisterRequestDto(string Username, string Password);

public sealed record LoginRequestDto(string Username, string Password, bool RememberMe);

public sealed record TokenLoginRequestDto(string Token);

public sealed record LogoutRequestDto();

public sealed record AuthResponseDto(
    bool Success,
    string? ErrorMessage = null,
    int? UserId = null,
    string? Username = null,
    string? Token = null,
    int AvatarVersion = 0,
    UserStatus Status = UserStatus.Online,
    ProfileDto? Profile = null);

public sealed record UploadAvatarRequestDto(string Base64Data);

public sealed record UploadAvatarResponseDto(
    bool Success,
    string? Error = null,
    int AvatarVersion = 0);

public sealed record DeleteAvatarRequestDto();

public sealed record DeleteAvatarResponseDto(bool Success, string? Error = null);

public sealed record GetAvatarRequestDto(int UserId);

public sealed record GetAvatarResponseDto(
    bool Success,
    string? Error = null,
    int UserId = 0,
    int AvatarVersion = 0,
    string? Base64Data = null);

public sealed record UserAvatarUpdatedDto(int UserId, int AvatarVersion);
