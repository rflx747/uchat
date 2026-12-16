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
