using System.Net.Sockets;
using Uchat.Shared;
using Uchat.Shared.Contracts;

if (args.Length != 2 || string.IsNullOrWhiteSpace(args[0]) || !int.TryParse(args[1], out int port) || port is < 1 or > 65535)
{
    Console.WriteLine("Usage: dotnet run --project Uchat.Client -- <server_ip_or_host> <port>");
    return;
}

string host = args[0];

Console.Write("Choose action (1 - Login, 2 - Register): ");
string? choice = Console.ReadLine()?.Trim();
bool isRegister = choice == "2";

Console.Write("Username: ");
string username = Console.ReadLine()?.Trim() ?? string.Empty;

Console.Write("Password: ");
string password = Console.ReadLine()?.Trim() ?? string.Empty;

if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
{
    Console.WriteLine("Username and password cannot be empty.");
    return;
}

using var cts = new CancellationTokenSource();
NetworkStream? activeStream = null;
var streamLock = new object();

Task receiveLoopTask = RunConnectionLoopAsync(host, port, isRegister, username, password, cts.Token);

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
        if (input.StartsWith("/chat ", StringComparison.OrdinalIgnoreCase))
        {
            string targetUser = input["/chat ".Length..].Trim();
            if (string.IsNullOrWhiteSpace(targetUser))
            {
                Console.WriteLine("Usage: /chat <username>");
                continue;
            }

            var packet = Packet.Create(PacketType.CreateChatRequest, new CreateChatRequestDto(targetUser));
            await PacketTransport.SendPacketAsync(streamToUse, packet, cts.Token);
        }
        else if (input.StartsWith("/msg ", StringComparison.OrdinalIgnoreCase))
        {
            string rest = input["/msg ".Length..].Trim();
            int spaceIndex = rest.IndexOf(' ');
            if (spaceIndex <= 0 || !int.TryParse(rest[..spaceIndex], out int chatId))
            {
                Console.WriteLine("Usage: /msg <chatId> <text>");
                continue;
            }

            string text = rest[(spaceIndex + 1)..].Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                Console.WriteLine("Message text cannot be empty.");
                continue;
            }

            var packet = Packet.Create(PacketType.SendMessageRequest, new SendMessageRequestDto(chatId, text));
            await PacketTransport.SendPacketAsync(streamToUse, packet, cts.Token);
        }
        else
        {
            Console.WriteLine("Available commands:");
            Console.WriteLine("  /chat <username>       - create a chat with user");
            Console.WriteLine("  /msg <chatId> <text>   - send message to chat");
            Console.WriteLine("  exit                   - quit");
        }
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

async Task RunConnectionLoopAsync(
    string serverHost,
    int serverPort,
    bool registerMode,
    string user,
    string pass,
    CancellationToken cancellationToken)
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

            Packet authPacket = registerMode
                ? Packet.Create(PacketType.RegisterRequest, new RegisterRequestDto(user, pass))
                : Packet.Create(PacketType.LoginRequest, new LoginRequestDto(user, pass, false));

            await PacketTransport.SendPacketAsync(stream, authPacket, cancellationToken);
            registerMode = false; // При переподключении выполняем вход, а не повторную регистрацию

            isFirstAttempt = false;

            while (!cancellationToken.IsCancellationRequested)
            {
                Packet? packet = await PacketTransport.ReceivePacketAsync(stream, cancellationToken);
                if (packet == null)
                {
                    break;
                }

                switch (packet.Type)
                {
                    case PacketType.AuthResponse:
                        var auth = packet.GetPayload<AuthResponseDto>();
                        if (auth is not null)
                        {
                            if (auth.Success)
                            {
                                Console.WriteLine($"[Auth] Success! Logged in as {auth.Username} (ID: {auth.UserId})");
                                Console.WriteLine("Commands: /chat <username> | /msg <chatId> <text> | exit");
                            }
                            else
                            {
                                Console.WriteLine($"[Auth Error] {auth.ErrorMessage}");
                                await cts.CancelAsync();
                            }
                        }
                        break;

                    case PacketType.ChatCreated:
                        var chat = packet.GetPayload<ChatCreatedDto>();
                        if (chat is not null)
                        {
                            Console.WriteLine($"[ChatCreated] Chat created! Chat ID: {chat.ChatId}");
                        }
                        break;

                    case PacketType.NewMessage:
                        var msg = packet.GetPayload<NewMessageDto>();
                        if (msg is not null)
                        {
                            string time = msg.SentAt.ToLocalTime().ToString("HH:mm:ss");
                            Console.WriteLine($"[Chat #{msg.ChatId}] [{time}] {msg.Sender}: {msg.Text}");
                        }
                        break;

                    case PacketType.SystemNotice:
                        Console.WriteLine($"[Server] {packet.Content}");
                        break;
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
