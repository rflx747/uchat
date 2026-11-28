using System.Net;
using System.Net.Sockets;
using Uchat.Shared;

if (args.Length != 2 || string.IsNullOrWhiteSpace(args[0]) || !int.TryParse(args[1], out int port) || port is < 1 or > 65535)
{
    Console.WriteLine("Usage: ./uchat <server_ip_or_host> <port>");
    return;
}

string host = args[0];

Console.Write("Enter your username: ");
string? username = Console.ReadLine();
if (string.IsNullOrWhiteSpace(username))
{
    username = $"User_{Random.Shared.Next(100, 999)}";
}

using var cts = new CancellationTokenSource();
NetworkStream? activeStream = null;
var streamLock = new object();

Task receiveLoopTask = RunConnectionLoopAsync(host, port, username.Trim(), cts.Token);

while (!cts.Token.IsCancellationRequested)
{
    string? input = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(input))
    {
        continue;
    }

    if (input.Equals("exit", StringComparison.OrdinalIgnoreCase))
    {
        await cts.CancelAsync();
        break;
    }

    NetworkStream? streamToUse;
    lock (streamLock)
    {
        streamToUse = activeStream;
    }

    if (streamToUse == null)
    {
        Console.WriteLine("[Disconnected: waiting for reconnection...]");
        continue;
    }

    try
    {
        await PacketTransport.SendPacketAsync(streamToUse, new Packet
        {
            Type = PacketType.ChatMessage,
            Content = input
        }, cts.Token);
    }
    catch (OperationCanceledException)
    {
        break;
    }
    catch
    {
        Console.WriteLine("[Send failed: connection lost]");
    }
}

await receiveLoopTask;

async Task RunConnectionLoopAsync(string serverHost, int serverPort, string user, CancellationToken cancellationToken)
{
    bool isFirstAttempt = true;

    while (!cancellationToken.IsCancellationRequested)
    {
        try
        {
            using var client = new TcpClient();
            if (isFirstAttempt)
            {
                Console.WriteLine($"Connecting to {serverHost}:{serverPort}...");
            }

            await client.ConnectAsync(serverHost, serverPort, cancellationToken);
            await using NetworkStream stream = client.GetStream();

            lock (streamLock)
            {
                activeStream = stream;
            }

            await PacketTransport.SendPacketAsync(stream, new Packet
            {
                Type = PacketType.Join,
                Sender = user
            }, cancellationToken);

            Console.WriteLine(isFirstAttempt
                ? "Connected! Type message and press Enter (or 'exit' to quit):"
                : "\n[Reconnected to server]");

            isFirstAttempt = false;

            while (!cancellationToken.IsCancellationRequested)
            {
                Packet? packet = await PacketTransport.ReceivePacketAsync(stream, cancellationToken);
                if (packet == null)
                {
                    break;
                }

                string time = packet.SentAt.ToString("HH:mm:ss");
                if (packet.Type == PacketType.SystemNotice)
                {
                    Console.WriteLine($"[{time}] * {packet.Content}");
                }
                else
                {
                    Console.WriteLine($"[{time}] {packet.Sender}: {packet.Content}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            break;
        }
        catch
        {
            
        }
        finally
        {
            lock (streamLock)
            {
                activeStream = null;
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            break;
        }

        Console.WriteLine("[Connection lost. Reconnecting in 3 seconds...]");
        isFirstAttempt = false;

        try
        {
            await Task.Delay(3000, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            break;
        }
    }
}
