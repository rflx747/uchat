using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Uchat.Shared;
using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Services;
using Uchat.Shared.Contracts;
using Uchat.Server.Networking;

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
    await db.Database.MigrateAsync();
}

var sessions = new ConcurrentDictionary<Guid, ClientSession>();
var authService = new AuthService();
var chatService = new ChatService();
var eventService = new EventService(); 
var taskService = new TaskService();
var router = new PacketRouter(sessions, authService, chatService, eventService, taskService);
using var shutdownCts = new CancellationTokenSource();
using var listener = new TcpListener(IPAddress.Any, port);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdownCts.Cancel();
    listener.Stop();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    shutdownCts.Cancel();
    listener.Stop();
};

listener.Start();

while (!shutdownCts.Token.IsCancellationRequested)
{
    TcpClient tcpClient;
    try
    {
        tcpClient = await listener.AcceptTcpClientAsync(shutdownCts.Token);
    }
    catch (OperationCanceledException)
    {
        break;
    }
    catch (ObjectDisposedException)
    {
        break;
    }

    _ = router.HandleClientAsync(tcpClient, shutdownCts.Token);
}
