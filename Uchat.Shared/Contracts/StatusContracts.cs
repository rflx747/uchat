namespace Uchat.Shared.Contracts;

public enum UserStatus
{
    Online = 0,
    Away = 1,
    DoNotDisturb = 2,
    Invisible = 3
}

public sealed record SetStatusRequestDto(UserStatus Status);

public sealed record SetStatusResponseDto(
    bool Success,
    string? ErrorMessage = null,
    UserStatus Status = UserStatus.Online);
