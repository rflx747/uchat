using System.Collections.Concurrent;
using Uchat.Shared.Contracts;

namespace Uchat.Server.Services;

public static class UserPresence
{
    private static readonly ConcurrentDictionary<int, UserStatus> Statuses = new();

    public static void Set(int userId, UserStatus status) => Statuses[userId] = status;

    public static UserStatus Of(int userId) =>
        Statuses.TryGetValue(userId, out var status) ? status : UserStatus.Online;

    public static bool IsInvisible(int userId) => Of(userId) == UserStatus.Invisible;
}
