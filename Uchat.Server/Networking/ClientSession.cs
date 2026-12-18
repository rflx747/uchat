using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Uchat.Shared;
using Microsoft.EntityFrameworkCore;
using Uchat.Server.Data;
using Uchat.Server.Services;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Networking;

sealed class ClientSession(Guid id, NetworkStream stream) : IDisposable
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private int _disposed;

    public Guid Id { get; } = id;
    public string Username { get; set; } = string.Empty;
    public int? UserId { get; set; }

    public async Task SendSafeAsync(Packet packet)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        bool lockAcquired = false;
        try
        {
            await _writeLock.WaitAsync();
            lockAcquired = true;

            if (Volatile.Read(ref _disposed) != 0)
                return;

            await PacketTransport.SendPacketAsync(stream, packet);
        }
        catch
        {
        }
        finally
        {
            if (lockAcquired)
            {
                try
                {
                    _writeLock.Release();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _writeLock.Dispose();
    }
}
