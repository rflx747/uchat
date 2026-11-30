using System.IO;
using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed class UchatClientService
{
    public static UchatClientService Instance { get; } = new();

    private TcpClient? _client;
    private NetworkStream? _stream;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private static readonly string TokenFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lumio",
        "session.token");

    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5000;

    public int? CurrentUserId { get; private set; }
    public string? CurrentUsername { get; private set; }

    private UchatClientService() { }

    private async Task EnsureConnectedAsync()
    {
        if (_client is { Connected: true } && _stream is not null)
            return;

        Disconnect();

        var client = new TcpClient();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await client.ConnectAsync(Host, Port, cts.Token);

        _client = client;
        _stream = client.GetStream();
    }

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
                Disconnect();
                return new AuthResponseDto(false, "Server closed the connection.");
            }

            var dto = response.GetPayload<AuthResponseDto>();
            return dto ?? new AuthResponseDto(false, "Invalid server response.");
        }
        catch (Exception)
        {
            Disconnect();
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
            SetCurrentUser(res);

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
            SetCurrentUser(res);
            if (rememberMe && !string.IsNullOrEmpty(res.Token))
                SaveToken(res.Token);
            else
                ClearToken();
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
            SetCurrentUser(res);
        else
            ClearToken();

        return res;
    }

    public async Task LogoutAsync()
    {
        ClearToken();
        CurrentUserId = null;
        CurrentUsername = null;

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
            Disconnect();
        }
        finally
        {
            _lock.Release();
        }
    }

    private void SetCurrentUser(AuthResponseDto res)
    {
        CurrentUserId = res.UserId;
        CurrentUsername = res.Username;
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

    public void Disconnect()
    {
        _stream?.Dispose();
        _client?.Dispose();
        _stream = null;
        _client = null;
    }


    private async Task<Packet?> SendAndReceiveAsync(Packet packet)
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureConnectedAsync();
            await PacketTransport.SendPacketAsync(_stream!, packet);
            return await PacketTransport.ReceivePacketAsync(_stream!);
        }
        catch
        {
            Disconnect();
            return null;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<CreateGroupResponseDto> CreateGroupAsync(string title, bool isStudyGroup)
    {
        var packet = Packet.Create(
            PacketType.CreateGroupRequest,
            new CreateGroupRequestDto(title, isStudyGroup));

        var res = await SendAndReceiveAsync(packet);
        if (res is null || res.Type != PacketType.CreateGroupResponse)
            return new CreateGroupResponseDto(false, "Cannot connect to server.");

        return res.GetPayload<CreateGroupResponseDto>()
            ?? new CreateGroupResponseDto(false, "Invalid server response.");
    }

    public async Task<GetChatsResponseDto> GetChatsAsync()
    {
        var packet = Packet.Create(PacketType.GetChatsRequest, new GetChatsRequestDto());

        var res = await SendAndReceiveAsync(packet);
        if (res is null || res.Type != PacketType.GetChatsResponse)
            return new GetChatsResponseDto(false, "Cannot connect to server.");

        return res.GetPayload<GetChatsResponseDto>()
            ?? new GetChatsResponseDto(false, "Invalid server response.");
    }
}