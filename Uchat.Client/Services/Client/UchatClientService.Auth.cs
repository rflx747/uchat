using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed partial class UchatClientService
{
    private async Task<AuthResponseDto> SendAuthRequestAsync(Packet packet)
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureConnectedAsync();
            await PacketTransport.SendPacketAsync(_stream!, packet);
            var response = await PacketTransport.ReceivePacketAsync(_stream!);

            if (response is null || response.Type != PacketType.AuthResponse)
            {
                CloseConnection();
                return new AuthResponseDto(false, "Server closed the connection.");
            }

            var dto = response.GetPayload<AuthResponseDto>();
            return dto ?? new AuthResponseDto(false, "Invalid server response.");
        }
        catch (Exception)
        {
            CloseConnection();
            return new AuthResponseDto(false, "Cannot connect to server. Make sure Uchat.Server is running.");
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<AuthResponseDto> RegisterAsync(string username, string password)
    {
        var packet = Packet.Create(
            PacketType.RegisterRequest,
            new RegisterRequestDto(username, password));

        var res = await SendAuthRequestAsync(packet);
        if (res.Success)
        {
            _sessionToken = res.Token;
            SetCurrentUser(res);
        }

        return res;
    }

    public async Task<AuthResponseDto> LoginAsync(string username, string password, bool rememberMe)
    {
        var packet = Packet.Create(
            PacketType.LoginRequest,
            new LoginRequestDto(username, password, rememberMe));

        var res = await SendAuthRequestAsync(packet);
        if (res.Success)
        {
            _sessionToken = res.Token;
            if (rememberMe && !string.IsNullOrEmpty(res.Token))
                SaveToken(res.Token);
            else
                ClearToken();

            SetCurrentUser(res);
        }

        return res;
    }

    public async Task<AuthResponseDto?> TryAutoLoginAsync()
    {
        var token = LoadToken();
        if (string.IsNullOrEmpty(token))
            return null;

        var packet = Packet.Create(
            PacketType.TokenLoginRequest,
            new TokenLoginRequestDto(token));

        var res = await SendAuthRequestAsync(packet);
        if (res.Success)
        {
            _sessionToken = string.IsNullOrEmpty(res.Token) ? token : res.Token;
            SetCurrentUser(res);
        }
        else
            ClearToken();

        return res;
    }

    public async Task LogoutAsync()
    {
        StopReadLoop();
        ClearToken();
        _sessionToken = null;
        CurrentUserId = null;
        CurrentUsername = null;
        CurrentAvatarVersion = 0;
        CurrentProfile = null;
        CurrentOnlineVisibility = OnlineVisibility.Everyone;
        CurrentAllowSearchByUsername = true;
        lock (_privacyLock)
            _blockedUsers.Clear();

        await _lock.WaitAsync();
        try
        {
            if (_client is { Connected: true } && _stream is not null)
            {
                await PacketTransport.SendPacketAsync(
                    _stream,
                    Packet.Create(PacketType.LogoutRequest, new LogoutRequestDto()));
            }
        }
        catch
        {
        }
        finally
        {
            _lock.Release();
        }

        Disconnect();
    }

    private void SetCurrentUser(AuthResponseDto res, bool startReadLoop = true)
    {
        CurrentUserId = res.UserId;
        CurrentUsername = res.Username;
        CurrentAvatarVersion = res.AvatarVersion;
        CurrentStatus = res.Status;
        CurrentProfile = res.Profile;

        if (startReadLoop)
        {
            StartReadLoop();
        }
    }

    private static void SaveToken(string token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFilePath)!);
        File.WriteAllText(TokenFilePath, token);
    }

    private static string? LoadToken() =>
        File.Exists(TokenFilePath) ? File.ReadAllText(TokenFilePath).Trim() : null;

    public static void ClearToken()
    {
        if (File.Exists(TokenFilePath))
            File.Delete(TokenFilePath);
    }

}
