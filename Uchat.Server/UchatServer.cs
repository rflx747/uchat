using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Uchat.Shared;
using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;

if (args.Length < 1 || !int.TryParse(args[0], out int port) || port is < 1 or > 65535)
{
    Console.WriteLine("Usage: ./uchat_server <port>");
    return;
}

bool isDaemon = args.Length > 1 && args[1] == "--daemon";
if (!isDaemon)
{
    string? exePath = Environment.ProcessPath;
    if (string.IsNullOrEmpty(exePath))
    {
        Console.WriteLine("Error: Cannot determine executable path.");
        return;
    }

    var startInfo = new ProcessStartInfo
    {
        FileName = exePath,
        Arguments = $"{port} --daemon",
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };

    try
    {
        using var testListener = new TcpListener(IPAddress.Any, port);
        testListener.Start();
        testListener.Stop();
    }
    catch (SocketException)
    {
        Console.WriteLine($"Error: Port {port} is already in use.");
        return;
    }

    var daemonProcess = Process.Start(startInfo);
    if (daemonProcess != null)
    {
        Console.WriteLine($"uchat_server started as daemon. PID: {daemonProcess.Id}");
    }
    return;
}

await using (var db = new AppDbContext())
{
    await db.Database.MigrateAsync();  // При старте демона автоматически создаём файл БД и применяем все миграции (развёртывания БД в "один клик")
}

var sessions = new ConcurrentDictionary<Guid, ClientSession>();
var listener = new TcpListener(IPAddress.Any, port);
listener.Start();

while (true)
{
    TcpClient tcpClient = await listener.AcceptTcpClientAsync();
    _ = HandleClientAsync(tcpClient, sessions);
}

static async Task HandleClientAsync(TcpClient tcpClient, ConcurrentDictionary<Guid, ClientSession> sessions)
{
    var sessionId = Guid.NewGuid();
    using (tcpClient)
    await using (NetworkStream stream = tcpClient.GetStream())
    using (var session = new ClientSession(sessionId, stream))
    {
        sessions[sessionId] = session;

        try
        {
            while (true)
            {
                Packet? packet = await PacketTransport.ReceivePacketAsync(stream);
                if (packet == null)
                {
                    break;
                }

                if (packet.Type == PacketType.Join)
                {
                    session.Username = string.IsNullOrWhiteSpace(packet.Sender) ? "Anonymous" : packet.Sender.Trim();
                    await BroadcastAsync(sessions, new Packet
                    {
                        Type = PacketType.SystemNotice,
                        Sender = "Server",
                        Content = $"{session.Username} joined the chat.",
                        SentAt = DateTime.Now
                    });
                }
                else if (packet.Type == PacketType.ChatMessage)
                {
                    packet.Sender = session.Username;
                    packet.SentAt = DateTime.Now;
                    await BroadcastAsync(sessions, packet);
                }
            }
        }
        catch
        {
        }
        finally
        {
            sessions.TryRemove(sessionId, out _);
            if (!string.IsNullOrEmpty(session.Username))
            {
                await BroadcastAsync(sessions, new Packet
                {
                    Type = PacketType.SystemNotice,
                    Sender = "Server",
                    Content = $"{session.Username} left the chat.",
                    SentAt = DateTime.Now
                });
            }
        }
    }
}

static async Task BroadcastAsync(ConcurrentDictionary<Guid, ClientSession> sessions, Packet packet)
{
    foreach (ClientSession session in sessions.Values)
    {
        await session.SendSafeAsync(packet);
    }
}

sealed class ClientSession(Guid id, NetworkStream stream) : IDisposable
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    public Guid Id { get; } = id;
    public string Username { get; set; } = string.Empty;

    public async Task SendSafeAsync(Packet packet)
    {
        await _writeLock.WaitAsync();
        try
        {
            await PacketTransport.SendPacketAsync(stream, packet);
        }
        catch
        {
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Dispose() => _writeLock.Dispose();
}
