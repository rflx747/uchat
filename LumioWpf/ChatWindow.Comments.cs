using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf;

public partial class ChatWindow
{
    private ChatEntry? _activeThreadChat;
    private ChatMessageItem? _activeThreadPost;
    private readonly ObservableCollection<ChatMessageItem> _activeThreadMessages = new();

    private bool IsCommentThreadOpen => _activeThreadPost != null && _activeThreadChat != null;
    private int? ActiveThreadRootMessageId => _activeThreadPost?.MessageId;

    private void BackToChannel_Click(object sender, RoutedEventArgs e)
    {
        CloseCommentThread(restoreMainList: true);
    }

    private void UpdateCommentThreadHeader(int count)
    {
        if (_activeThreadChat == null || CommentThreadSubtitle == null)
            return;

        var word = count == 1 ? "comment" : "comments";
        CommentThreadSubtitle.Text = $"{_activeThreadChat.Name} • {count} {word}";
    }

    private void UpdateCommentThreadEmptyHint(string? loadingText = null)
    {
        if (CommentThreadEmptyHint == null)
            return;

        if (!IsCommentThreadOpen)
        {
            CommentThreadEmptyHint.Visibility = Visibility.Collapsed;
            return;
        }

        if (!string.IsNullOrEmpty(loadingText))
        {
            CommentThreadEmptyHint.Text = loadingText;
            CommentThreadEmptyHint.Visibility = Visibility.Visible;
            return;
        }

        CommentThreadEmptyHint.Text = "No comments yet. Be the first to comment!";
        CommentThreadEmptyHint.Visibility = _activeThreadMessages.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private async Task OpenCommentThreadAsync(ChatEntry chat, int chatId, ChatMessageItem post)
    {
        if (post.MessageId <= 0)
            return;

        CancelEdit();
        CancelReply();
        ClearAttachment();
        ResetVoiceOnContextChange();
        SetMessageInputText(string.Empty);

        _activeThreadChat = chat;
        _activeThreadPost = post;
        _activeThreadMessages.Clear();

        CommentThreadPostSender.Text = $"{post.Sender} (post)";
        CommentThreadPostTime.Text = post.SentAt.ToString("dd.MM HH:mm");
        CommentThreadPostPreview.Text = BuildClientMessagePreview(post.Text, post.AttachmentName, post.IsMedia);
        UpdateCommentThreadHeader(post.CommentCount);

        CommentThreadBanner.Visibility = Visibility.Visible;
        UpdatePinnedBanner();
        UpdateChannelInputState();

        MessagesList.ItemsSource = _activeThreadMessages;
        UpdateCommentThreadEmptyHint("Loading comments...");

        var res = await UchatClientService.Instance.GetMessagesAsync(chatId, null, post.MessageId);
        if (!ReferenceEquals(_activeThreadPost, post) || !ReferenceEquals(_activeThreadChat, chat))
            return;

        if (!res.Success)
        {
            UpdateCommentThreadEmptyHint(res.Error ?? "Failed to load comments.");
            return;
        }

        var me = UchatClientService.Instance.CurrentUsername;
        if (res.Messages != null)
        {
            foreach (var m in res.Messages)
            {
                if (m.MessageId > 0 && _activeThreadMessages.Any(x => x.MessageId == m.MessageId))
                    continue;

                bool isMine = string.Equals(m.Sender, me, StringComparison.OrdinalIgnoreCase);
                _activeThreadMessages.Add(new ChatMessageItem(
                    m.MessageId,
                    m.Sender,
                    m.Text,
                    m.SentAt.ToLocalTime(),
                    isMine,
                    m.EditedAtUtc?.ToLocalTime(),
                    m.AttachmentName,
                    m.AttachmentSize,
                    m.IsMedia,
                    m.ReplyToMessageId,
                    m.ReplyToSender,
                    m.ReplyToText,
                    m.ForwardedFromSender,
                    false,
                    m.Reactions,
                    me,
                    commentCount: 0,
                    showCommentsButton: false));
            }
        }

        RefreshDateSeparators(_activeThreadMessages);
        post.CommentCount = _activeThreadMessages.Count;
        UpdateCommentThreadHeader(_activeThreadMessages.Count);
        UpdateCommentThreadEmptyHint();

        if (_activeThreadMessages.Count > 0)
            MessagesList.ScrollIntoView(_activeThreadMessages[^1]);

        MessageInput.Focus();
    }

    private void CloseCommentThread(bool restoreMainList = true)
    {
        if (!IsCommentThreadOpen)
            return;

        var returnPost = _activeThreadPost;
        _activeThreadChat = null;
        _activeThreadPost = null;
        _activeThreadMessages.Clear();

        CancelEdit();
        CancelReply();
        ClearAttachment();
        ResetVoiceOnContextChange();
        SetMessageInputText(string.Empty);

        if (CommentThreadBanner != null)
            CommentThreadBanner.Visibility = Visibility.Collapsed;
        if (CommentThreadEmptyHint != null)
            CommentThreadEmptyHint.Visibility = Visibility.Collapsed;

        if (restoreMainList && selectedChat != null)
        {
            MessagesList.ItemsSource = selectedChat.Messages;
            UpdatePinnedBanner();
            UpdateChannelInputState();

            if (returnPost != null && selectedChat.Messages.Contains(returnPost))
                MessagesList.ScrollIntoView(returnPost);
        }
    }

    private bool TryHandleIncomingThreadMessage(ChatEntry chat, NewMessageDto dto, bool isMine, string? me)
    {
        if (dto.ThreadRootMessageId is not int rootId)
            return false;

        var rootPost = chat.Messages.FirstOrDefault(m => m.MessageId == rootId);
        if (rootPost != null)
            rootPost.CommentCount = dto.CommentCount;

        if (IsCommentThreadOpen &&
            _activeThreadChat?.ChatId == dto.ChatId &&
            _activeThreadPost?.MessageId == rootId)
        {
            if (dto.MessageId <= 0 || !_activeThreadMessages.Any(m => m.MessageId == dto.MessageId))
            {
                var item = new ChatMessageItem(
                    dto.MessageId,
                    dto.Sender,
                    dto.Text,
                    dto.SentAt.ToLocalTime(),
                    isMine,
                    dto.EditedAtUtc?.ToLocalTime(),
                    dto.AttachmentName,
                    dto.AttachmentSize,
                    dto.IsMedia,
                    dto.ReplyToMessageId,
                    dto.ReplyToSender,
                    dto.ReplyToText,
                    dto.ForwardedFromSender,
                    false,
                    dto.Reactions,
                    me,
                    commentCount: 0,
                    showCommentsButton: false);

                _activeThreadMessages.Add(item);
                RefreshDateSeparators(_activeThreadMessages);
                UpdateCommentThreadEmptyHint();
                MessagesList.ScrollIntoView(item);
            }

            UpdateCommentThreadHeader(dto.CommentCount);
        }

        return true;
    }

    private void TryHandleThreadMessageEdited(MessageEditedDto dto)
    {
        if (!IsCommentThreadOpen || _activeThreadChat?.ChatId != dto.ChatId)
            return;

        if (_activeThreadPost?.MessageId == dto.MessageId)
        {
            CommentThreadPostPreview.Text = BuildClientMessagePreview(
                dto.Text,
                _activeThreadPost.AttachmentName,
                _activeThreadPost.IsMedia);
        }

        var threadMsg = _activeThreadMessages.FirstOrDefault(m => m.MessageId == dto.MessageId);
        if (threadMsg != null)
        {
            threadMsg.Text = dto.Text;
            threadMsg.EditedAt = dto.EditedAtUtc.ToLocalTime();
        }
    }

    private bool TryHandleThreadMessageDeleted(ChatEntry? chat, MessageDeletedDto dto)
    {
        if (dto.ThreadRootMessageId is int rootId)
        {
            var rootPost = chat?.Messages.FirstOrDefault(m => m.MessageId == rootId);
            if (rootPost != null && dto.UpdatedCommentCount.HasValue)
                rootPost.CommentCount = dto.UpdatedCommentCount.Value;

            if (IsCommentThreadOpen &&
                _activeThreadChat?.ChatId == dto.ChatId &&
                _activeThreadPost?.MessageId == rootId)
            {
                var threadMsg = _activeThreadMessages.FirstOrDefault(m => m.MessageId == dto.MessageId);
                if (threadMsg != null)
                {
                    if (ReferenceEquals(editingMessage, threadMsg))
                        CancelEdit();
                    if (ReferenceEquals(replyingToMessage, threadMsg))
                        CancelReply();

                    _activeThreadMessages.Remove(threadMsg);
                    RefreshDateSeparators(_activeThreadMessages);
                }

                UpdateCommentThreadHeader(dto.UpdatedCommentCount ?? _activeThreadMessages.Count);
                UpdateCommentThreadEmptyHint();
            }

            return true;
        }

        if (IsCommentThreadOpen &&
            _activeThreadChat?.ChatId == dto.ChatId &&
            _activeThreadPost?.MessageId == dto.MessageId)
        {
            CloseCommentThread(restoreMainList: true);
        }

        return false;
    }

    private void TryHandleThreadReactionsUpdated(MessageReactionsUpdatedDto dto)
    {
        if (!IsCommentThreadOpen || _activeThreadChat?.ChatId != dto.ChatId)
            return;

        var threadMsg = _activeThreadMessages.FirstOrDefault(m => m.MessageId == dto.MessageId);
        if (threadMsg != null)
            threadMsg.SetReactions(dto.Reactions, UchatClientService.Instance.CurrentUsername);
    }
}