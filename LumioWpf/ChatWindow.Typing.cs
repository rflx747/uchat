using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Uchat.Shared.Contracts;
using LumioWpf.Services;
namespace LumioWpf;

public partial class ChatWindow
{
    private readonly Dictionary<int, Dictionary<int, (string Username, DateTime ExpiresUtc)>> _remoteTypingUsers = new();
    private DispatcherTimer? _localTypingStopTimer;
    private DispatcherTimer? _remoteTypingCleanupTimer;
    private int? _activeTypingChatId;
    private DateTime _lastTypingSentUtc = DateTime.MinValue;

    private void MessageInput_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (editingMessage != null)
            return;

        if (selectedChat?.ChatId is not int chatId)
            return;

        if (string.IsNullOrWhiteSpace(MessageInput.Text))
        {
            StopTypingForCurrentChat();
            return;
        }

        if (_activeTypingChatId != chatId)
        {
            StopTypingForCurrentChat();
            _activeTypingChatId = chatId;
            _lastTypingSentUtc = DateTime.UtcNow;
            _ = UchatClientService.Instance.SendTypingStatusAsync(chatId, true);
        }
        else if ((DateTime.UtcNow - _lastTypingSentUtc).TotalSeconds >= 2.0)
        {
            _lastTypingSentUtc = DateTime.UtcNow;
            _ = UchatClientService.Instance.SendTypingStatusAsync(chatId, true);
        }

        RestartLocalTypingStopTimer();
    }

    private void RestartLocalTypingStopTimer()
    {
        if (_localTypingStopTimer == null)
        {
            _localTypingStopTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _localTypingStopTimer.Tick += (_, _) => StopTypingForCurrentChat();
        }

        _localTypingStopTimer.Stop();
        _localTypingStopTimer.Start();
    }

    private void StopTypingForCurrentChat()
    {
        _localTypingStopTimer?.Stop();

        if (_activeTypingChatId is int prevChatId)
        {
            _activeTypingChatId = null;
            _lastTypingSentUtc = DateTime.MinValue;
            _ = UchatClientService.Instance.SendTypingStatusAsync(prevChatId, false);
        }
    }

    private void DisposeTypingTimers()
    {
        StopTypingForCurrentChat();
        _remoteTypingCleanupTimer?.Stop();
    }

    private void OnTypingStatusReceived(TypingStatusDto dto)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (dto.UserId == UchatClientService.Instance.CurrentUserId)
                return;

            if (dto.IsTyping)
            {
                if (!_remoteTypingUsers.TryGetValue(dto.ChatId, out var users))
                {
                    users = new Dictionary<int, (string Username, DateTime ExpiresUtc)>();
                    _remoteTypingUsers[dto.ChatId] = users;
                }

                users[dto.UserId] = (dto.Username, DateTime.UtcNow.AddSeconds(4.5));
                EnsureRemoteTypingCleanupTimer();
            }
            else if (_remoteTypingUsers.TryGetValue(dto.ChatId, out var users))
            {
                users.Remove(dto.UserId);
                if (users.Count == 0)
                    _remoteTypingUsers.Remove(dto.ChatId);
            }

            if (selectedChat?.ChatId == dto.ChatId)
                UpdateConversationHeaderStatus();
        });
    }

    private void ClearTypingUser(int chatId, string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
            return;

        if (!_remoteTypingUsers.TryGetValue(chatId, out var users))
            return;

        var matchingIds = users
            .Where(kv => string.Equals(kv.Value.Username, username, StringComparison.OrdinalIgnoreCase))
            .Select(kv => kv.Key)
            .ToList();

        if (matchingIds.Count == 0)
            return;

        foreach (var id in matchingIds)
            users.Remove(id);

        if (users.Count == 0)
            _remoteTypingUsers.Remove(chatId);

        if (selectedChat?.ChatId == chatId)
            UpdateConversationHeaderStatus();
    }

    private void EnsureRemoteTypingCleanupTimer()
    {
        if (_remoteTypingCleanupTimer == null)
        {
            _remoteTypingCleanupTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _remoteTypingCleanupTimer.Tick += (_, _) => CleanupExpiredTypingUsers();
        }

        if (!_remoteTypingCleanupTimer.IsEnabled)
            _remoteTypingCleanupTimer.Start();
    }

    private void CleanupExpiredTypingUsers()
    {
        var now = DateTime.UtcNow;
        bool activeChatAffected = false;
        int? activeChatId = selectedChat?.ChatId;

        foreach (var chatId in _remoteTypingUsers.Keys.ToList())
        {
            var users = _remoteTypingUsers[chatId];
            var expired = users.Where(kv => kv.Value.ExpiresUtc <= now).Select(kv => kv.Key).ToList();

            foreach (var userId in expired)
                users.Remove(userId);

            if (expired.Count > 0 && activeChatId == chatId)
                activeChatAffected = true;

            if (users.Count == 0)
                _remoteTypingUsers.Remove(chatId);
        }

        if (_remoteTypingUsers.Count == 0)
            _remoteTypingCleanupTimer?.Stop();

        if (activeChatAffected)
            UpdateConversationHeaderStatus();
    }

    private bool TryGetTypingDisplayText(int chatId, bool isPrivate, out string text)
    {
        text = string.Empty;

        if (!_remoteTypingUsers.TryGetValue(chatId, out var users) || users.Count == 0)
            return false;

        var now = DateTime.UtcNow;
        var names = users.Values
            .Where(v => v.ExpiresUtc > now)
            .Select(v => v.Username)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (names.Count == 0)
            return false;

        if (isPrivate)
        {
            text = "typing...";
            return true;
        }

        text = names.Count switch
        {
            1 => $"{names[0]} is typing...",
            2 => $"{names[0]}, {names[1]} are typing...",
            _ => $"{names[0]}, {names[1]} and {names.Count - 2} more are typing..."
        };
        return true;
    }
}