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

public class PinnedChat
{
    public bool IsSelected { get; set; }

    public ChatEntry? Chat { get; set; }
    public Brush StatusBrush { get; init; } = StatusStyle.DotBrush(true, UserStatus.Online);
    public string Name { get; }
    public SymbolRegular Icon { get; }
    public Visibility Online { get; }
    public bool IsExpanded { get; }
    public string LastMessage { get; }
    public int Unread { get; }
    public bool IsMuted { get; }
    public Visibility UnreadVisibility => Unread > 0 ? Visibility.Visible : Visibility.Collapsed;
    public ImageSource? AvatarImage { get; }

    public PinnedChat(
        string name,
        SymbolRegular icon,
        bool online,
        bool isExpanded = false,
        string lastMessage = "",
        int unread = 0,
        ImageSource? avatarImage = null,
        bool isMuted = false)
    {
        Name = name;
        Icon = icon;
        Online = online
            ? Visibility.Visible
            : Visibility.Collapsed;

        IsExpanded = isExpanded;
        LastMessage = lastMessage;
        Unread = unread;
        AvatarImage = avatarImage;
        IsMuted = isMuted;
    }
}

public class ChatEntry : INotifyPropertyChanged
{
    private string name = "";
    private string type = "";
    private bool isOnline;
    private UserStatus status = UserStatus.Online;
    private int unreadCount;
    private bool isMuted;
    private ImageSource? avatarImage;
    private DateTime? lastMessageAtLocal;

    public int Id { get; set; }
    public int? ChatId { get; set; }
    public int? OtherUserId { get; set; }
    public bool IsHistoryLoaded { get; set; }
    public bool IsPinned { get; set; }
    public DateTime? PinnedAtUtc { get; set; }
    public string Role { get; set; } = "Member";
    public bool CommentsEnabled { get; set; } = true;
    public bool IsPublic { get; set; } = true;
    public bool IsPreview { get; set; }
    public int OtherLastReadMessageId { get; set; }
    public int? PinnedMessageId { get; set; }
    public string? PinnedMessageSender { get; set; }
    public string? PinnedMessagePreview { get; set; }
    public List<PinnedMessageDto> PinnedMessages { get; } = [];
    public int ActivePinnedIndex { get; set; }
    public string LastMessageTimeDisplay => FormatChatListTime(lastMessageAtLocal);


     public bool IsMuted
    {
        get => isMuted;
        set
        {
            if (isMuted == value)
                return;

            isMuted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMuted)));
        }
    }

    public ImageSource? AvatarImage
    {
        get => avatarImage;
        set
        {
            if (ReferenceEquals(avatarImage, value))
                return;

            avatarImage = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AvatarImage)));
        }
    }

    public DateTime? LastMessageAtLocal
    {
        get => lastMessageAtLocal;
        set
        {
            if (lastMessageAtLocal == value)
                return;

            lastMessageAtLocal = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastMessageAtLocal)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastMessageTimeDisplay)));
        }
    }

    private static string FormatChatListTime(DateTime? localTime)
    {
        if (!localTime.HasValue)
            return string.Empty;

        var dt = localTime.Value;
        var today = DateTime.Today;
        var msgDate = dt.Date;

        if (msgDate == today)
            return dt.ToString("HH:mm");

        if (msgDate >= today.AddDays(-6) && msgDate < today)
            return dt.ToString("ddd", System.Globalization.CultureInfo.InvariantCulture);

        return dt.ToString("dd.MM.yyyy");
    }

    public int UnreadCount
    {
        get => unreadCount;
        set
        {
            if (unreadCount == value)
                return;

            unreadCount = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UnreadCount)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasUnread)));
        }
    }

    public bool HasUnread => UnreadCount > 0;

    public string Name
    {
        get => name;
        set
        {
            if (name == value)
                return;

            name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
        }
    }

    public string Type
    {
        get => type;
        set
        {
            if (type == value)
                return;

            type = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Type)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OnlineVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SubtitleText)));
        }
    }

    public bool IsOnline
    {
        get => isOnline;
        set
        {
            if (isOnline == value)
                return;

            isOnline = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOnline)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OnlineVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBrush)));
        }
    }

    public UserStatus Status
    {
        get => status;
        set
        {
            if (status == value)
                return;

            status = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBrush)));
        }
    }

    public Brush StatusBrush => StatusStyle.DotBrush(IsOnline, Status);

    public Visibility OnlineVisibility =>
        Type == "Private" && IsOnline ? Visibility.Visible : Visibility.Collapsed;

    public string StatusText =>
        Type == "Private"
            ? StatusStyle.Label(IsOnline, Status)
            : Type;

    public ObservableCollection<ChatMessageItem> Messages { get; } = new();

    public string DisplayName => $"{Name} - {Type}";

    public event PropertyChangedEventHandler? PropertyChanged;
    private string _typingText = string.Empty;
    private string _draftText = string.Empty;

    public string TypingText
    {
        get => _typingText;
        set
        {
            var next = value ?? string.Empty;
            if (_typingText == next)
                return;

            _typingText = next;
            NotifySubtitleChanged();
        }
    }

    public string DraftText
    {
        get => _draftText;
        set
        {
            var next = value ?? string.Empty;
            if (_draftText == next)
                return;

            _draftText = next;
            NotifySubtitleChanged();
        }
    }

    public bool IsTypingActive => !string.IsNullOrEmpty(_typingText);

    public bool HasDraft => !IsTypingActive && !string.IsNullOrWhiteSpace(_draftText);

    public string SubtitleText
    {
        get
        {
            if (IsTypingActive)
                return _typingText;

            if (!string.IsNullOrWhiteSpace(_draftText))
            {
                var oneLine = _draftText.Replace("\r", " ").Replace("\n", " ").Trim();
                return $"Draft: {oneLine}";
            }

            return Type;
        }
    }

    private void NotifySubtitleChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TypingText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DraftText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTypingActive)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasDraft)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SubtitleText)));
    }
}
