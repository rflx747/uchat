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
    private bool _isRestoringDraft;
    private int _lastInputEmojiCount;
    private bool _isProgrammaticInputChange;

  private void MessageInput_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Text) && CountEmojiUnits(e.Text) > 0)
        {
            e.Handled = true;
            InsertTextIntoMessageInput(e.Text);
        }
    }

    private void MessageInput_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        UpdateMessageInputPlaceholder();

        string currentText = GetMessageInputText();
        int currentEmojiCount = CountEmojiUnits(currentText);
        bool emojiAddedByUser = !_isRestoringDraft && !_isProgrammaticInputChange && currentEmojiCount > _lastInputEmojiCount;
        _lastInputEmojiCount = currentEmojiCount;

        if (emojiAddedByUser)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (MessageInput == null)
                    return;

                var probe = MessageInput.CaretPosition;
                while (probe != null &&
                       probe.GetPointerContext(System.Windows.Documents.LogicalDirection.Forward) == System.Windows.Documents.TextPointerContext.ElementEnd &&
                       probe.Parent is not System.Windows.Documents.Paragraph)
                {
                    var next = probe.GetNextContextPosition(System.Windows.Documents.LogicalDirection.Forward);
                    if (next == null)
                        break;
                    probe = next;
                }

                var adjacent = probe?.GetAdjacentElement(System.Windows.Documents.LogicalDirection.Forward);
                if (adjacent is System.Windows.Documents.TextElement te &&
                    (te is System.Windows.Documents.InlineUIContainer || te.GetType().Namespace == "Emoji.Wpf"))
                {
                    var afterEmoji = te.ElementEnd.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
                    if (afterEmoji != null)
                        MessageInput.CaretPosition = afterEmoji;
                }
            }, DispatcherPriority.Input);
        }

        if (_isRestoringDraft || editingMessage != null)
            return;

        if (selectedChat != null && !string.IsNullOrEmpty(selectedChat.DraftText))
            selectedChat.DraftText = string.IsNullOrWhiteSpace(currentText)
                ? string.Empty
                : currentText;

        if (selectedChat?.ChatId is not int chatId)
            return;

        if (string.IsNullOrWhiteSpace(currentText))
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

            if (UchatClientService.Instance.IsUserBlocked(dto.UserId) || UchatClientService.Instance.IsUserBlocked(dto.Username))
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
            
            UpdateChatListTypingIndicator(dto.ChatId);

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

        UpdateChatListTypingIndicator(chatId);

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
        var affectedChatIds = new List<int>();

        foreach (var chatId in _remoteTypingUsers.Keys.ToList())
        {
            var users = _remoteTypingUsers[chatId];
            var expired = users.Where(kv => kv.Value.ExpiresUtc <= now).Select(kv => kv.Key).ToList();

            foreach (var userId in expired)
                users.Remove(userId);

            if (expired.Count > 0)
            {
                affectedChatIds.Add(chatId);
                if (activeChatId == chatId)
                    activeChatAffected = true;
            }

            if (users.Count == 0)
                _remoteTypingUsers.Remove(chatId);
        }

        if (_remoteTypingUsers.Count == 0)
            _remoteTypingCleanupTimer?.Stop();

        foreach (var affectedChatId in affectedChatIds)
            UpdateChatListTypingIndicator(affectedChatId);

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

    private void UpdateChatListTypingIndicator(int chatId)
    {
        var chat = chats.FirstOrDefault(c => c.ChatId == chatId);
        if (chat == null)
            return;

        bool isPrivate = chat.Type == "Private";
        chat.TypingText = TryGetChatListTypingDisplayText(chatId, isPrivate, out var typingText)
            ? typingText
            : string.Empty;
    }

    private bool TryGetChatListTypingDisplayText(int chatId, bool isPrivate, out string text)
    {
        text = string.Empty;

        if (!_remoteTypingUsers.TryGetValue(chatId, out var users) || users.Count == 0)
            return false;

        var now = DateTime.UtcNow;
        var names = users.Values
            .Where(x => x.ExpiresUtc > now)
            .Select(x => x.Username)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (names.Count == 0)
            return false;

        if (isPrivate)
        {
            text = "typing...";
            return true;
        }

        text = names.Count == 1
            ? $"{names[0]} is typing..."
            : $"{names.Count} typing...";

        return true;
    }

    private void SaveCurrentChatDraft()
    {
        if (selectedChat == null || editingMessage != null || MessageInput == null)
            return;

        string currentText = GetMessageInputText();
        selectedChat.DraftText = string.IsNullOrWhiteSpace(currentText)
            ? string.Empty
            : currentText;
    }

    private void RestoreSelectedChatDraft()
    {
        if (MessageInput == null)
            return;

        _isRestoringDraft = true;
        try
        {
            SetMessageInputText(selectedChat?.DraftText ?? string.Empty);
        }
        finally
        {
            _isRestoringDraft = false;
        }
    }

    private string GetMessageInputText()
    {
        if (MessageInput?.Document == null)
            return string.Empty;

        var sb = new System.Text.StringBuilder();
        bool firstBlock = true;

        foreach (var block in MessageInput.Document.Blocks)
        {
            if (!firstBlock)
                sb.Append('\n');
            firstBlock = false;

            if (block is System.Windows.Documents.Paragraph paragraph)
                AppendInlinesText(paragraph.Inlines, sb);
        }

        return sb.ToString();
    }

    private static void AppendInlinesText(
        System.Windows.Documents.InlineCollection inlines,
        System.Text.StringBuilder sb)
    {
        foreach (var inline in inlines)
        {
            if (inline is System.Windows.Documents.Run run)
            {
                sb.Append(run.Text);
            }
            else if (inline is System.Windows.Documents.LineBreak)
            {
                sb.Append('\n');
            }
            else if (inline.GetType().GetProperty("Text")?.GetValue(inline) is string inlineText)
            {
                sb.Append(inlineText);
            }
            else if (inline is System.Windows.Documents.Span span)
            {
                AppendInlinesText(span.Inlines, sb);
            }
            else if (inline is System.Windows.Documents.InlineUIContainer container && container.Child != null)
            {
                if (container.Child.GetType().GetProperty("Text")?.GetValue(container.Child) is string childText)
                    sb.Append(childText);
                else if (container.Child.GetValue(Emoji.Wpf.Image.SourceProperty) is string emojiSource)
                    sb.Append(emojiSource);
            }
        }
    }

    private void SetMessageInputText(string text)
    {
        if (MessageInput == null)
            return;

        _isProgrammaticInputChange = true;
        try
        {
            MessageInput.Document.Blocks.Clear();
            var paragraph = new System.Windows.Documents.Paragraph
            {
                Margin = new System.Windows.Thickness(0)
            };

            if (!string.IsNullOrEmpty(text))
                paragraph.Inlines.Add(new System.Windows.Documents.Run(text));

            MessageInput.Document.Blocks.Add(paragraph);
            MessageInput.CaretPosition = MessageInput.Document.ContentEnd;
            _lastInputEmojiCount = CountEmojiUnits(text);
            UpdateMessageInputPlaceholder();
        }
        finally
        {
            _isProgrammaticInputChange = false;
        }
    }

    private void InsertTextIntoMessageInput(string text)
    {
        if (MessageInput == null || string.IsNullOrEmpty(text))
            return;

        _isProgrammaticInputChange = true;
        try
        {
            var range = new System.Windows.Documents.TextRange(
                MessageInput.Selection.Start,
                MessageInput.Selection.End);
            range.Text = text;
            MessageInput.CaretPosition =
                range.End.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward)
                ?? range.End;
            _lastInputEmojiCount = CountEmojiUnits(GetMessageInputText());
            UpdateMessageInputPlaceholder();
        }
        finally
        {
            _isProgrammaticInputChange = false;
        }
    }

    private static int CountEmojiUnits(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        int count = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c))
            {
                count++;
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    i++;
            }
            else if ((c >= '\u2300' && c <= '\u23FF') ||
                     (c >= '\u2600' && c <= '\u27BF') ||
                     (c >= '\u2B00' && c <= '\u2BFF'))
            {
                count++;
            }
        }

        return count;
    }

    private void UpdateMessageInputPlaceholder()
    {
        if (MessageInput == null || MessageInputPlaceholder == null)
            return;

        MessageInputPlaceholder.Visibility = string.IsNullOrEmpty(GetMessageInputText())
            ? System.Windows.Visibility.Visible
            : System.Windows.Visibility.Collapsed;
    }

    private void ClearBlockedTypingUsers()
    {
        var client = UchatClientService.Instance;
        var affectedChats = new List<int>();

        foreach (var chatId in _remoteTypingUsers.Keys.ToList())
        {
            var users = _remoteTypingUsers[chatId];
            var blockedIds = users
                .Where(kv => client.IsUserBlocked(kv.Key) || client.IsUserBlocked(kv.Value.Username))
                .Select(kv => kv.Key)
                .ToList();

            if (blockedIds.Count == 0)
                continue;

            foreach (var id in blockedIds)
                users.Remove(id);

            if (users.Count == 0)
                _remoteTypingUsers.Remove(chatId);

            affectedChats.Add(chatId);
        }

        foreach (int chatId in affectedChats)
        {
            UpdateChatListTypingIndicator(chatId);
            if (selectedChat?.ChatId == chatId)
                UpdateConversationHeaderStatus();
        }
    }
}