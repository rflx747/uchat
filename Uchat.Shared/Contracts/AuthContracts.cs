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
    string? Token = null);