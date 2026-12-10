using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Data.Entities;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public class AuthService
{
    private readonly byte[] _jwtSecret;

    public AuthService()
    {
        var keyPath = Path.Combine(AppContext.BaseDirectory, "jwt.key");
        if (File.Exists(keyPath))
        {
            _jwtSecret = File.ReadAllBytes(keyPath);
        }
        else
        {
            _jwtSecret = RandomNumberGenerator.GetBytes(32);
            File.WriteAllBytes(keyPath, _jwtSecret);
        }
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterRequestDto dto)
    {
        var username = dto.Username?.Trim() ?? string.Empty;
        var password = dto.Password ?? string.Empty;

        if (username.Length is < 3 or > 32)
            return new AuthResponseDto(false, "Username must be 3-32 characters.");

        if (password.Length < 8)
            return new AuthResponseDto(false, "Password must be at least 8 characters long.");

        await using var db = new AppDbContext();

        var usernameLower = username.ToLower();
        if (await db.Users.AnyAsync(u => u.Username.ToLower() == usernameLower))
            return new AuthResponseDto(false, "Username is already taken.");

        var user = new User
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var token = GenerateJwt(user);
        return new AuthResponseDto(true, null, user.Id, user.Username, token, user.AvatarVersion);
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequestDto dto)
    {
        var username = dto.Username?.Trim() ?? string.Empty;
        var password = dto.Password ?? string.Empty;

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
            return new AuthResponseDto(false, "Enter your username and password.");

        await using var db = new AppDbContext();

        var usernameLower = username.ToLower();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == usernameLower);

        if (user is null || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
            return new AuthResponseDto(false, "Invalid username or password.");

        var token = GenerateJwt(user);
        return new AuthResponseDto(true, null, user.Id, user.Username, token, user.AvatarVersion);
    }

    public async Task<AuthResponseDto> LoginWithTokenAsync(TokenLoginRequestDto dto)
    {
        if (!TryValidateJwt(dto.Token, out var userId))
            return new AuthResponseDto(false, "Session expired. Please sign in again.");

        await using var db = new AppDbContext();
        var user = await db.Users.FindAsync(userId);

        if (user is null)
            return new AuthResponseDto(false, "Account not found.");

        return new AuthResponseDto(true, null, user.Id, user.Username, dto.Token, user.AvatarVersion);
    }

    private string GenerateJwt(User user)
    {
        var header = Base64UrlEncode(Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}"""));
        var exp = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
        var payloadJson = JsonSerializer.Serialize(new { sub = user.Id, name = user.Username, exp });
        var payload = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));

        var dataToSign = $"{header}.{payload}";
        using var hmac = new HMACSHA256(_jwtSecret);
        var signature = Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(dataToSign)));

        return $"{dataToSign}.{signature}";
    }

    private bool TryValidateJwt(string? token, out int userId)
    {
        userId = 0;
        if (string.IsNullOrWhiteSpace(token)) return false;

        var parts = token.Split('.');
        if (parts.Length != 3) return false;

        var dataToSign = $"{parts[0]}.{parts[1]}";
        using var hmac = new HMACSHA256(_jwtSecret);
        var expectedSig = hmac.ComputeHash(Encoding.UTF8.GetBytes(dataToSign));
        var actualSig = Base64UrlDecode(parts[2]);

        if (actualSig is null || !CryptographicOperations.FixedTimeEquals(expectedSig, actualSig))
            return false;

        var payloadBytes = Base64UrlDecode(parts[1]);
        if (payloadBytes is null) return false;

        using var doc = JsonDocument.Parse(payloadBytes);
        if (!doc.RootElement.TryGetProperty("exp", out var expProp) ||
            expProp.GetInt64() < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            return false;

        if (!doc.RootElement.TryGetProperty("sub", out var subProp))
            return false;

        userId = subProp.GetInt32();
        return true;
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
        try { return Convert.FromBase64String(padded); }
        catch { return null; }
    }
}