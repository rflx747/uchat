using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumioWpf.Services;
using Uchat.Shared.Contracts;
using Wpf.Ui.Controls;

namespace LumioWpf;

public class ChatMessageItem(
    int messageId,
    string sender,
    string text,
    DateTime sentAt,
    bool isMine,
    DateTime? editedAt = null,
    string? attachmentName = null,
    long? attachmentSize = null,
    bool isMedia = false,
    int? replyToMessageId = null,
    string? replyToSender = null,
    string? replyToText = null,
    string? forwardedFromSender = null,
    bool isRead = false,
    IEnumerable<ReactionSummaryDto>? initialReactions = null,
    string? currentUsername = null,
    int commentCount = 0,
    bool showCommentsButton = false) : INotifyPropertyChanged
{
    private static readonly HashSet<string> InlineImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"
    };

    private static readonly HashSet<string> InlineVideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v"
    };

    private string _text = text;
    private DateTime? _editedAt = editedAt;
    private System.Windows.Media.ImageSource? _inlineImage;
    private bool _isImageLoading;
    private bool _inlineImageFailed;

    public int MessageId { get; } = messageId;
    public string Sender { get; } = sender;
    public DateTime SentAt { get; } = sentAt;
    public bool IsMine { get; } = isMine;
    public string? AttachmentName { get; } = attachmentName;
    public long? AttachmentSize { get; } = attachmentSize;
    public bool IsMedia { get; } = isMedia;
    public bool HasAttachment => !string.IsNullOrEmpty(AttachmentName);
    public bool IsImageAttachment =>
        HasAttachment &&
        InlineImageExtensions.Contains(System.IO.Path.GetExtension(AttachmentName ?? string.Empty));
    public bool IsVideoAttachment =>
        HasAttachment &&
        InlineVideoExtensions.Contains(System.IO.Path.GetExtension(AttachmentName ?? string.Empty));
    public bool IsVisualMediaAttachment => IsImageAttachment || IsVideoAttachment;
    public bool IsVoiceAttachment =>
        HasAttachment &&
        !string.IsNullOrEmpty(AttachmentName) &&
        AttachmentName.StartsWith("voice_", StringComparison.OrdinalIgnoreCase) &&
        (AttachmentName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
         AttachmentName.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
         AttachmentName.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ||
         AttachmentName.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase));

    public bool IsFileAttachment => HasAttachment && !IsVisualMediaAttachment && !IsVoiceAttachment;

    private bool _isVoicePlaying;
    private bool _isVoiceLoading;
    private double _voiceProgress;
    private string? _voiceDurationText;

    public bool IsVoicePlaying
    {
        get => _isVoicePlaying;
        set
        {
            if (_isVoicePlaying == value) return;
            _isVoicePlaying = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVoicePlaying)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoicePlaySymbol)));
        }
    }

    public bool IsVoiceLoading
    {
        get => _isVoiceLoading;
        set
        {
            if (_isVoiceLoading == value) return;
            _isVoiceLoading = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVoiceLoading)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoicePlaySymbol)));
        }
    }

    public string VoicePlaySymbol => _isVoiceLoading ? "…" : (_isVoicePlaying ? "⏸" : "▶");

    public double VoiceProgress
    {
        get => _voiceProgress;
        set
        {
            if (Math.Abs(_voiceProgress - value) < 0.05) return;
            _voiceProgress = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoiceProgress)));
        }
    }

    public string DefaultVoiceDurationText => EstimateVoiceDuration(AttachmentSizeDisplay);

    public string VoiceDurationText
    {
        get => string.IsNullOrEmpty(_voiceDurationText) ? DefaultVoiceDurationText : _voiceDurationText;
        set
        {
            if (_voiceDurationText == value) return;
            _voiceDurationText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoiceDurationText)));
        }
    }

    private static string EstimateVoiceDuration(string? sizeText)
    {
        if (string.IsNullOrWhiteSpace(sizeText))
            return "0:00";

        var parts = sizeText.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return "0:00";

        string numPart = parts[0].Replace(',', '.');
        if (!double.TryParse(numPart,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double value))
        {
            return "0:00";
        }

        string unit = parts.Length > 1 ? parts[1].ToUpperInvariant() : "B";
        double bytes = unit switch
        {
            "MB" => value * 1024 * 1024,
            "KB" => value * 1024,
            _ => value
        };

        int totalSeconds = Math.Max(1, (int)Math.Round(Math.Max(0, bytes - 44) / 32000.0));
        return $"{totalSeconds / 60}:{totalSeconds % 60:D2}";
    }

    public string VideoExtensionBadge
    {
        get
        {
            string ext = System.IO.Path.GetExtension(AttachmentName ?? string.Empty).TrimStart('.').ToUpperInvariant();
            return string.IsNullOrEmpty(ext) ? "VIDEO" : ext;
        }
    }
    private bool _isRead = isRead;
    private bool _isHighlighted;

    private bool _isBlockedAuthor;
    private bool _isRevealed;

    public bool IsBlockedAuthor
    {
        get => _isBlockedAuthor;
        set
        {
            if (_isBlockedAuthor == value) return;
            _isBlockedAuthor = value;
            if (!value) _isRevealed = false;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBlockedAuthor)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHiddenBlocked)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsNormalContentVisible)));
        }
    }

    public bool IsRevealed
    {
        get => _isRevealed;
        set
        {
            if (_isRevealed == value) return;
            _isRevealed = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRevealed)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHiddenBlocked)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsNormalContentVisible)));
        }
    }

    public bool IsHiddenBlocked => _isBlockedAuthor && !_isRevealed;
    public bool IsNormalContentVisible => !_isBlockedAuthor || _isRevealed;

    public int? ReplyToMessageId { get; } = replyToMessageId;
    public string? ReplyToSender { get; } = replyToSender;
    public string? ReplyToText { get; } = replyToText;
    public bool HasReply => ReplyToMessageId.HasValue;

    public string? ForwardedFromSender { get; } = forwardedFromSender;
    public bool IsForwarded => !string.IsNullOrWhiteSpace(ForwardedFromSender);
    public string ForwardedDisplay => IsForwarded ? $"Forwarded from {ForwardedFromSender}" : string.Empty;

    public bool IsRead
    {
        get => _isRead;
        set
        {
            if (_isRead == value)
                return;

            _isRead = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRead)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReadStatusText)));
        }
    }

    public string ReadStatusText => _isRead ? "✓✓" : "✓";

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set
        {
            if (_isHighlighted == value)
                return;

            _isHighlighted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHighlighted)));
        }
    }
    public string AttachmentSizeDisplay =>
        AttachmentSize.HasValue ? FormatFileSize(AttachmentSize.Value) : string.Empty;

    public System.Windows.Media.ImageSource? InlineImage
    {
        get => _inlineImage;
        set
        {
            if (ReferenceEquals(_inlineImage, value))
                return;

            _inlineImage = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(InlineImage)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasInlineImage)));
        }
    }

    public bool HasInlineImage => _inlineImage != null;

    public bool IsImageLoading
    {
        get => _isImageLoading;
        set
        {
            if (_isImageLoading == value)
                return;

            _isImageLoading = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsImageLoading)));
        }
    }

    public bool InlineImageFailed
    {
        get => _inlineImageFailed;
        set
        {
            if (_inlineImageFailed == value)
                return;

            _inlineImageFailed = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(InlineImageFailed)));
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
                return;

            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
        }
    }

    public DateTime? EditedAt
    {
        get => _editedAt;
        set
        {
            if (_editedAt == value)
                return;

            _editedAt = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EditedAt)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEdited)));
        }
    }

    public bool IsEdited => _editedAt.HasValue;

    public string Display => HasAttachment
        ? (string.IsNullOrEmpty(Text)
            ? $"[{SentAt:HH:mm}] {(IsMine ? "You" : Sender)}: [File: {AttachmentName}]"
            : $"[{SentAt:HH:mm}] {(IsMine ? "You" : Sender)}: [File: {AttachmentName}] {Text}")
        : $"[{SentAt:HH:mm}] {(IsMine ? "You" : Sender)}: {Text}";

    public static string FormatFileSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:0.#} KB";
        return $"{bytes / (1024.0 * 1024.0):0.##} MB";
    }
    private bool _isFirstUnread;

    public bool IsFirstUnread
    {
        get => _isFirstUnread;
        set
        {
            if (_isFirstUnread == value)
                return;

            _isFirstUnread = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFirstUnread)));
        }
    }

    private bool _showDateSeparator;
    public bool ShowDateSeparator
    {
        get => _showDateSeparator;
        set
        {
            if (_showDateSeparator == value)
                return;
            _showDateSeparator = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowDateSeparator)));
        }
    }

    private string _dateSeparatorText = string.Empty;
    public string DateSeparatorText
    {
        get => _dateSeparatorText;
        set
        {
            if (_dateSeparatorText == value)
                return;
            _dateSeparatorText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DateSeparatorText)));
        }
    }

    public ObservableCollection<ReactionChipItem> Reactions { get; } =
        CreateReactionCollection(messageId, initialReactions, currentUsername);

    public bool HasReactions => Reactions.Count > 0;

    public void SetReactions(IEnumerable<ReactionSummaryDto>? reactions, string? currentUser)
    {
        Reactions.Clear();
        if (reactions != null)
        {
            foreach (var r in reactions)
            {
                bool mine = !string.IsNullOrEmpty(currentUser) &&
                            r.Usernames.Any(u => string.Equals(u, currentUser, StringComparison.OrdinalIgnoreCase));
                string tooltip = r.Usernames.Count > 0 ? string.Join(", ", r.Usernames) : r.Emoji;
                Reactions.Add(new ReactionChipItem(MessageId, r.Emoji, r.Count, mine, tooltip));
            }
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasReactions)));
    }

    private static ObservableCollection<ReactionChipItem> CreateReactionCollection(
        int msgId,
        IEnumerable<ReactionSummaryDto>? reactions,
        string? currentUser)
    {
        var list = new ObservableCollection<ReactionChipItem>();
        if (reactions != null)
        {
            foreach (var r in reactions)
            {
                bool mine = !string.IsNullOrEmpty(currentUser) &&
                            r.Usernames.Any(u => string.Equals(u, currentUser, StringComparison.OrdinalIgnoreCase));
                string tooltip = r.Usernames.Count > 0 ? string.Join(", ", r.Usernames) : r.Emoji;
                list.Add(new ReactionChipItem(msgId, r.Emoji, r.Count, mine, tooltip));
            }
        }
        return list;
    }

    private int _commentCount = commentCount;
    private bool _showCommentsButton = showCommentsButton;

    public int CommentCount
    {
        get => _commentCount;
        set
        {
            if (_commentCount == value)
                return;

            _commentCount = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommentCount)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommentsButtonText)));
        }
    }

    public bool ShowCommentsButton
    {
        get => _showCommentsButton;
        set
        {
            if (_showCommentsButton == value)
                return;

            _showCommentsButton = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowCommentsButton)));
        }
    }

    public string CommentsButtonText => _commentCount switch
    {
        <= 0 => "Leave a comment",
        1 => "1 comment",
        _ => $"{_commentCount} comments"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class ReactionChipItem(
    int messageId,
    string emoji,
    int count,
    bool isMineReacted,
    string tooltipText)
{
    public int MessageId { get; } = messageId;
    public string Emoji { get; } = emoji;
    public int Count { get; } = count;
    public bool IsMineReacted { get; } = isMineReacted;
    public string TooltipText { get; } = tooltipText;
}
