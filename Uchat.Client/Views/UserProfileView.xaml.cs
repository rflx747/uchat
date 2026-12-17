using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf;

public partial class UserProfileWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly int _userId;
    private UserProfileDto? _profile;

    public bool OpenChatRequested { get; private set; }
    public string? TargetUsername => _profile?.Username;

    public UserProfileWindow(int userId)
    {
        InitializeComponent();
        _userId = userId;
        Loaded += UserProfileWindow_Loaded;
        Closed += UserProfileWindow_Closed;

        var client = UchatClientService.Instance;
        client.UserStatusChanged += OnUserStatusChanged;
        client.UserAvatarUpdated += OnUserAvatarUpdated;
        client.UserUsernameChanged += OnUserUsernameChanged;
        client.UserProfileUpdated += OnUserProfileUpdated;
    }

    private async void UserProfileWindow_Loaded(object sender, RoutedEventArgs e)
    {
        var res = await UchatClientService.Instance.GetUserProfileAsync(_userId);
        LoadingPanel.Visibility = Visibility.Collapsed;

        if (!res.Success || res.Profile is null)
        {
            ErrorText.Text = res.Error ?? "Failed to load user profile.";
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        _profile = res.Profile;
        ApplyProfile(_profile);
        ContentScroll.Visibility = Visibility.Visible;

        if (_profile.AvatarVersion > 0)
        {
            _ = LoadAvatarAsync(_profile.UserId);
        }
    }

    private void ApplyProfile(UserProfileDto p)
    {
        ProfileName.Text = string.IsNullOrWhiteSpace(p.DisplayName) ? p.Username : p.DisplayName;
        ProfileUsername.Text = $"@{p.Username}";
        ProfileStatusDot.Fill = StatusStyle.DotBrush(p.IsOnline, p.Status);
        ProfileStatus.Text = StatusStyle.Label(p.IsOnline, p.Status);
        ProfileStatus.Foreground = StatusStyle.TextBrush(p.IsOnline, p.Status);
        ProfileDescription.Text = string.IsNullOrWhiteSpace(p.Description) ? "No description yet." : p.Description;
        ProfileUniversity.Text = string.IsNullOrWhiteSpace(p.University) ? "Not specified" : p.University;
        ProfileRole.Text = string.IsNullOrWhiteSpace(p.Role) ? "Not specified" : p.Role;
        ProfileGroup.Text = string.IsNullOrWhiteSpace(p.StudyGroup) ? "Not specified" : p.StudyGroup;
        ProfileJoined.Text = $"Member since {p.CreatedAtUtc.ToLocalTime():dd MMM yyyy}";

        if (p.UserId == UchatClientService.Instance.CurrentUserId)
        {
            ActionsPanel.Visibility = Visibility.Collapsed;
        }
        else
        {
            UpdateContactButton(p.IsContact);
            MessageButton.IsEnabled = !p.IsBlockedByMe;
            if (p.IsBlockedByMe)
            {
                MessageButton.Content = "Blocked";
            }
        }
    }

    private void UpdateContactButton(bool isContact)
    {
        ContactButton.Content = isContact ? "Remove contact" : "Add to contacts";
    }

    private async Task LoadAvatarAsync(int userId)
    {
        var avatarRes = await UchatClientService.Instance.GetAvatarAsync(userId);
        if (!avatarRes.Success || string.IsNullOrEmpty(avatarRes.Base64Data))
            return;

        try
        {
            byte[] bytes = Convert.FromBase64String(avatarRes.Base64Data);
            var bitmap = new BitmapImage();
            using (var ms = new MemoryStream(bytes))
            {
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = ms;
                bitmap.EndInit();
            }
            bitmap.Freeze();
            AvatarBrush.ImageSource = bitmap;
        }
        catch
        {
        }
    }

    private async void MessageButton_Click(object sender, RoutedEventArgs e)
    {
        if (_profile is null)
            return;

        MessageButton.IsEnabled = false;
        await UchatClientService.Instance.CreateChatAsync(_profile.Username);
        OpenChatRequested = true;
        Close();
    }

    private async void ContactButton_Click(object sender, RoutedEventArgs e)
    {
        if (_profile is null)
            return;

        ContactButton.IsEnabled = false;
        if (_profile.IsContact)
        {
            var res = await UchatClientService.Instance.RemoveContactAsync(_profile.UserId);
            if (res.Success)
            {
                _profile = _profile with { IsContact = false };
                UpdateContactButton(false);
            }
        }
        else
        {
            var res = await UchatClientService.Instance.AddContactAsync(_profile.Username);
            if (res.Success)
            {
                _profile = _profile with { IsContact = true };
                UpdateContactButton(true);
            }
        }
        ContactButton.IsEnabled = true;
    }

    private void UserProfileWindow_Closed(object? sender, EventArgs e)
    {
        var client = UchatClientService.Instance;
        client.UserStatusChanged -= OnUserStatusChanged;
        client.UserAvatarUpdated -= OnUserAvatarUpdated;
        client.UserUsernameChanged -= OnUserUsernameChanged;
        client.UserProfileUpdated -= OnUserProfileUpdated;
    }

    private void OnUserStatusChanged(UserStatusChangedDto dto)
    {
        if (dto.UserId != _userId)
            return;

        Dispatcher.Invoke(() =>
        {
            if (_profile is null)
                return;

            _profile = _profile with { IsOnline = dto.IsOnline, Status = dto.Status };
            ProfileStatusDot.Fill = StatusStyle.DotBrush(dto.IsOnline, dto.Status);
            ProfileStatus.Text = StatusStyle.Label(dto.IsOnline, dto.Status);
            ProfileStatus.Foreground = StatusStyle.TextBrush(dto.IsOnline, dto.Status);
        });
    }

    private void OnUserAvatarUpdated(UserAvatarUpdatedDto dto)
    {
        if (dto.UserId != _userId)
            return;

        Dispatcher.Invoke(() =>
        {
            if (_profile is null)
                return;

            _profile = _profile with { AvatarVersion = dto.AvatarVersion };
            if (dto.AvatarVersion <= 0)
            {
                AvatarBrush.ImageSource = null;
            }
            else
            {
                _ = LoadAvatarAsync(_userId);
            }
        });
    }

    private void OnUserUsernameChanged(UserUsernameChangedDto dto)
    {
        if (dto.UserId != _userId)
            return;

        Dispatcher.Invoke(() =>
        {
            if (_profile is null)
                return;

            _profile = _profile with { Username = dto.NewUsername };
            ProfileUsername.Text = $"@{dto.NewUsername}";
            if (string.IsNullOrWhiteSpace(_profile.DisplayName))
                ProfileName.Text = dto.NewUsername;
        });
    }

    private void OnUserProfileUpdated(UserProfileUpdatedDto dto)
    {
        if (dto.UserId != _userId)
            return;

        Dispatcher.Invoke(() =>
        {
            if (_profile is null)
                return;

            _profile = _profile with
            {
                DisplayName = dto.Profile.DisplayName,
                Description = dto.Profile.Description,
                Role = dto.Profile.Role,
                University = dto.Profile.University,
                StudyGroup = dto.Profile.Group
            };
            ApplyProfile(_profile);
        });
    }

}
