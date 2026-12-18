using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using LumioWpf.Services;
using LumioWpf.Themes;
using Uchat.Shared.Contracts;
using Microsoft.Win32;

namespace LumioWpf.Views;

public partial class SettingsView : UserControl
{
    private readonly LocalSettings preferences = LocalSettings.Current;
    private bool _isUpdatingPrivacyUi;
    private bool isInitializingWallpaper;

    public SettingsView()
    {
        InitializeComponent();

        MessageNotifications.IsChecked = preferences.Messages;
        GroupNotifications.IsChecked = preferences.Groups;
        NotificationSounds.IsChecked = preferences.Sounds;
        EventReminders.IsChecked = preferences.Events;
        TaskReminders.IsChecked = preferences.Tasks;
        MessagePreview.IsChecked = preferences.Preview;
        StudyMode.IsChecked = preferences.Study;
        MutePersonal.IsChecked = preferences.MutePersonal;
        KeepCalendar.IsChecked = preferences.KeepCalendar;
        KeepTasks.IsChecked = preferences.KeepTasks;
        AutoDownloadMediaSwitch.IsChecked = preferences.AutoDownloadMedia;

        UpdateStudyControls();
        LoadWallpaperSettings();

        Loaded += async (_, _) =>
        {
            RefreshThemeCards();
            UchatClientService.Instance.PrivacyChanged -= OnPrivacyChanged;
            UchatClientService.Instance.PrivacyChanged += OnPrivacyChanged;
            await LoadPrivacySettingsAsync();
            RefreshStorageSizes();

            if (Window.GetWindow(this) is Window parentWindow)
            {
                parentWindow.Activated -= ParentWindow_Activated;
                parentWindow.Activated += ParentWindow_Activated;
            }
        };

        LayoutUpdated += (_, _) =>
        {
            string expectedLight = (ThemeManager.IsLight && !ThemeManager.IsCustom) ? "Active" : "Select";
            string expectedCustom = ThemeManager.IsCustom ? "Active" : "Select";

            if (LightThemeState.Text != expectedLight || CustomThemeState.Text != expectedCustom)
                RefreshThemeCards();
        };

        void SavePreferences()
        {
            preferences.Messages = MessageNotifications.IsChecked == true;
            preferences.Groups = GroupNotifications.IsChecked == true;
            preferences.Events = EventReminders.IsChecked == true;
            preferences.Tasks = TaskReminders.IsChecked == true;
            preferences.Preview = MessagePreview.IsChecked == true;
            preferences.Study = StudyMode.IsChecked == true;
            preferences.MutePersonal = MutePersonal.IsChecked == true;
            preferences.KeepCalendar = KeepCalendar.IsChecked == true;
            preferences.KeepTasks = KeepTasks.IsChecked == true;
            preferences.AutoDownloadMedia = AutoDownloadMediaSwitch.IsChecked == true;

            UpdateStudyControls();

            preferences.Save();
        }

        var controls = new System.Windows.Controls.Primitives.ToggleButton[]
        {
            MessageNotifications,
            GroupNotifications,
            EventReminders,
            TaskReminders,
            MessagePreview,
            StudyMode,
            MutePersonal,
            KeepCalendar,
            KeepTasks,
            AutoDownloadMediaSwitch
        };

        NotificationSounds.Checked += NotificationSound_Changed;
        NotificationSounds.Unchecked += NotificationSound_Changed;

        foreach (var control in controls)
        {
            control.Checked += (_, _) => SavePreferences();
            control.Unchecked += (_, _) => SavePreferences();
        }

        Unloaded += (_, _) =>
        {
            SavePreferences();
            UchatClientService.Instance.PrivacyChanged -= OnPrivacyChanged;

            if (Window.GetWindow(this) is Window parentWindow)
                parentWindow.Activated -= ParentWindow_Activated;
        };
    }

    internal void RefreshNotificationSound()
    {
        NotificationSounds.IsChecked = preferences.Sounds;
    }

    private void NotificationSound_Changed(object sender, RoutedEventArgs e)
    {
        bool enabled = NotificationSounds.IsChecked == true;

        if (preferences.Sounds == enabled)
            return;

        preferences.Sounds = enabled;
        preferences.Save();

        if (Window.GetWindow(this) is ChatWindow window)
            window.RefreshNotificationSoundIndicator();
    }

    private void LightTheme_Click(object sender, RoutedEventArgs e)
    {
        ThemeManager.Apply(true);
        RefreshIndicator();
        RefreshThemeCards();
    }

    private void DarkTheme_Click(object sender, RoutedEventArgs e)
    {
        ThemeManager.Apply(false);
        RefreshIndicator();
        RefreshThemeCards();
    }

    private void RefreshThemeCards()
    {
        bool custom = ThemeManager.IsCustom;
        bool light = ThemeManager.IsLight && !custom;
        bool dark = !ThemeManager.IsLight && !custom;

        LightThemeState.Text = light ? "Active" : "Select";
        DarkThemeState.Text = dark ? "Active" : "Select";
        CustomThemeState.Text = custom ? "Active" : "Select";

        LightThemeCard.SetResourceReference(
            Border.BorderBrushProperty,
            light ? "Brush900D30" : "Brush65303D");

        DarkThemeCard.SetResourceReference(
            Border.BorderBrushProperty,
            dark ? "Brush900D30" : "Brush65303D");

        CustomThemeCard.SetResourceReference(
            Border.BorderBrushProperty,
            custom ? "Brush900D30" : "Brush65303D");
    }

    private void RefreshIndicator()
    {
        if (Window.GetWindow(this) is ChatWindow window)
            window.RefreshThemeIndicator();
    }

    private void PreviewNotification_Click(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        string previewText = preferences.Preview
            ? "Alex: Hey! Are you coming to the study session?"
            : "New message";

        ReminderService.ShowNotice(owner, "Notification preview", previewText, NotificationKind.Message);
    }

    private async void PreviewReminder_Click(object sender, RoutedEventArgs e)
    {
        await Services.ReminderService.ShowAllAsync(Window.GetWindow(this));
    }

    private void CustomTheme_Click(object sender, RoutedEventArgs e)
    {
        var window = new CustomThemeWindow
        {
            Owner = Window.GetWindow(this)
        };

        window.ShowDialog();
        RefreshIndicator();
        RefreshThemeCards();
    }

    private void UpdateStudyControls()
    {
        bool enabled = StudyMode.IsChecked == true;
        MutePersonal.IsEnabled = enabled;
        KeepCalendar.IsEnabled = enabled;
        KeepTasks.IsEnabled = enabled;
    }

    private async void PrivacyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingPrivacyUi)
            return;

        var visibility = OnlineVisibilityCombo.SelectedIndex switch
        {
            1 => OnlineVisibility.Contacts,
            2 => OnlineVisibility.Nobody,
            _ => OnlineVisibility.Everyone
        };

        bool allowSearch = SearchByUsernameCombo.SelectedIndex != 1;

        PrivacyStatusText.Visibility = Visibility.Collapsed;
        var res = await UchatClientService.Instance.UpdatePrivacySettingsAsync(visibility, allowSearch);
        if (!res.Success)
        {
            PrivacyStatusText.Text = res.Error ?? "Failed to update privacy settings.";
            PrivacyStatusText.Visibility = Visibility.Visible;
            RefreshPrivacyUi();
        }
    }

    private void OpenBlockedUsers_Click(object sender, RoutedEventArgs e)
    {
        BlockedUsersStatusText.Visibility = Visibility.Collapsed;
        PrivacyMainPanel.Visibility = Visibility.Collapsed;
        BlockedUsersPanel.Visibility = Visibility.Visible;
        UpdateBlockInputButtons();
        BlockUsernameInput.Focus();
    }

    private void BackToPrivacy_Click(object sender, RoutedEventArgs e)
    {
        BlockedUsersPanel.Visibility = Visibility.Collapsed;
        PrivacyMainPanel.Visibility = Visibility.Visible;
    }

    private void BlockUsernameInput_TextChanged(object sender, TextChangedEventArgs e) =>
        UpdateBlockInputButtons();

    private async void BlockUser_Click(object sender, RoutedEventArgs e)
    {
        string username = BlockUsernameInput.Text.Trim();
        if (string.IsNullOrEmpty(username))
            return;

        BlockUserButton.IsEnabled = false;
        BlockedUsersStatusText.Visibility = Visibility.Collapsed;

        var res = await UchatClientService.Instance.BlockUserAsync(username: username);
        if (!res.Success)
        {
            BlockedUsersStatusText.Text = res.Error ?? "Failed to block user.";
            BlockedUsersStatusText.Visibility = Visibility.Visible;
            UpdateBlockInputButtons();
            return;
        }

        BlockUsernameInput.Clear();
        RefreshPrivacyUi();
    }

    private async void UnblockByInput_Click(object sender, RoutedEventArgs e)
    {
        string username = BlockUsernameInput.Text.Trim();
        var target = UchatClientService.Instance.GetBlockedUsersSnapshot()
            .FirstOrDefault(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));

        if (target is null)
            return;

        UnblockUserButton.IsEnabled = false;
        if (await UnblockTargetAsync(target.UserId))
            BlockUsernameInput.Clear();
    }

    private void OnPrivacyChanged() =>
    Dispatcher.InvokeAsync(RefreshPrivacyUi);

    private async Task LoadPrivacySettingsAsync()
    {
        var res = await UchatClientService.Instance.GetPrivacySettingsAsync();
        RefreshPrivacyUi();

        if (!res.Success)
        {
            PrivacyStatusText.Text = res.Error ?? "Failed to load privacy settings.";
            PrivacyStatusText.Visibility = Visibility.Visible;
        }
    }

    private void RefreshPrivacyUi()
    {
        var client = UchatClientService.Instance;
        _isUpdatingPrivacyUi = true;
        try
        {
            OnlineVisibilityCombo.SelectedIndex = client.CurrentOnlineVisibility switch
            {
                OnlineVisibility.Contacts => 1,
                OnlineVisibility.Nobody => 2,
                _ => 0
            };

            SearchByUsernameCombo.SelectedIndex = client.CurrentAllowSearchByUsername ? 0 : 1;
        }
        finally
        {
            _isUpdatingPrivacyUi = false;
        }

        var blocked = client.GetBlockedUsersSnapshot();
        BlockedUsersCountHint.Text = blocked.Count switch
        {
            0 => "No blocked users",
            1 => "1 blocked user",
            _ => $"{blocked.Count} blocked users"
        };

        RenderBlockedUsersList(blocked);
        UpdateBlockInputButtons();
    }

    private void RenderBlockedUsersList(IReadOnlyList<BlockedUserDto> blocked)
    {
        BlockedUsersList.Children.Clear();

        if (blocked.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "You haven't blocked anyone yet.",
                FontSize = 13,
                Opacity = 0.65,
                Margin = new Thickness(0, 8, 0, 0)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
            BlockedUsersList.Children.Add(empty);
            return;
        }

        foreach (var user in blocked.OrderBy(u => u.Username, StringComparer.OrdinalIgnoreCase))
        {
            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameText = new TextBlock
            {
                Text = user.Username,
                FontSize = 15,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            nameText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");
            Grid.SetColumn(nameText, 0);

            var unblockBtn = new Button
            {
                Content = "Unblock",
                Style = (Style)FindResource("PageButton"),
                MinHeight = 34,
                Padding = new Thickness(14, 6, 14, 6),
                FontSize = 13
            };
            unblockBtn.Click += async (_, _) =>
            {
                unblockBtn.IsEnabled = false;
                await UnblockTargetAsync(user.UserId);
            };
            Grid.SetColumn(unblockBtn, 1);

            rowGrid.Children.Add(nameText);
            rowGrid.Children.Add(unblockBtn);

            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Child = rowGrid
            };
            card.SetResourceReference(Border.BackgroundProperty, "Brush26060D");
            card.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

            BlockedUsersList.Children.Add(card);
        }
    }

    private void UpdateBlockInputButtons()
    {
        string username = BlockUsernameInput.Text.Trim();
        if (string.IsNullOrEmpty(username))
        {
            BlockUserButton.IsEnabled = false;
            UnblockUserButton.IsEnabled = false;
            return;
        }

        bool isBlocked = UchatClientService.Instance.IsUserBlocked(username);
        BlockUserButton.IsEnabled = !isBlocked;
        UnblockUserButton.IsEnabled = isBlocked;
    }

    private async Task<bool> UnblockTargetAsync(int userId)
    {
        BlockedUsersStatusText.Visibility = Visibility.Collapsed;
        var res = await UchatClientService.Instance.UnblockUserAsync(userId);
        if (!res.Success)
        {
            BlockedUsersStatusText.Text = res.Error ?? "Failed to unblock user.";
            BlockedUsersStatusText.Visibility = Visibility.Visible;
            RefreshPrivacyUi();
            return false;
        }

        RefreshPrivacyUi();
        return true;
    }

    private void LoadWallpaperSettings()
    {
        isInitializingWallpaper = true;

        double dimming = Math.Clamp(preferences.ChatWallpaperDimming, 0, 0.85);
        WallpaperDimSlider.Value = dimming;
        WallpaperPreviewDim.Opacity = dimming;
        WallpaperDimText.Text = $"{Math.Round(dimming * 100)}%";

        string? path = preferences.ChatWallpaperPath;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            WallpaperPreviewBrush.ImageSource = LoadBitmap(path, 500);
            WallpaperPreviewLayer.Visibility = Visibility.Visible;
            ResetWallpaperButton.IsEnabled = true;
        }
        else
        {
            WallpaperPreviewBrush.ImageSource = null;
            WallpaperPreviewLayer.Visibility = Visibility.Collapsed;
            ResetWallpaperButton.IsEnabled = false;
        }

        isInitializingWallpaper = false;
    }

    private void ChooseWallpaper_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose chat wallpaper",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp"
        };

        if (dialog.ShowDialog() != true)
            return;

        string targetPath = dialog.FileName;

        try
        {
            if (!string.IsNullOrEmpty(preferences.UserDirectory))
            {
                Directory.CreateDirectory(preferences.UserDirectory);

                foreach (var old in Directory.GetFiles(preferences.UserDirectory, "wallpaper_*"))
                {
                    try { File.Delete(old); } catch { }
                }

                string ext = Path.GetExtension(dialog.FileName);
                targetPath = Path.Combine(
                    preferences.UserDirectory,
                    $"wallpaper_{DateTime.UtcNow.Ticks}{ext}");

                File.Copy(dialog.FileName, targetPath, true);
            }

            preferences.ChatWallpaperPath = targetPath;
            preferences.Save();

            LoadWallpaperSettings();
            LocalSettings.NotifyWallpaperChanged();
        }
        catch
        {
        }
    }

    private void ResetWallpaper_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(preferences.UserDirectory) && Directory.Exists(preferences.UserDirectory))
        {
            foreach (var old in Directory.GetFiles(preferences.UserDirectory, "wallpaper_*"))
            {
                try { File.Delete(old); } catch { }
            }
        }

        preferences.ChatWallpaperPath = null;
        preferences.Save();

        LoadWallpaperSettings();
        LocalSettings.NotifyWallpaperChanged();
    }

    private void WallpaperDimSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (isInitializingWallpaper || WallpaperPreviewDim == null || WallpaperDimText == null)
            return;

        double dimming = Math.Clamp(e.NewValue, 0, 0.85);
        WallpaperPreviewDim.Opacity = dimming;
        WallpaperDimText.Text = $"{Math.Round(dimming * 100)}%";

        preferences.ChatWallpaperDimming = dimming;
        preferences.Save();
        LocalSettings.NotifyWallpaperChanged();
    }

    private static BitmapImage LoadBitmap(string path, int decodeWidth)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        bitmap.DecodePixelWidth = decodeWidth;
        bitmap.UriSource = new Uri(path, UriKind.Absolute);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void RefreshStorageSizes()
    {
        if (DownloadsSizeText == null || CacheSizeText == null)
            return;

        long downloads = StorageService.GetDownloadsSizeBytes();
        long cache = StorageService.GetCacheSizeBytes();

        DownloadsSizeText.Text = $"Folder size: {StorageService.FormatSize(downloads)}";
        CacheSizeText.Text = $"Cached media and avatars: {StorageService.FormatSize(cache)}";
    }

    private void OpenDownloads_Click(object sender, RoutedEventArgs e)
    {
        StorageService.OpenDownloadsFolder();
    }

    private void ClearCache_Click(object sender, RoutedEventArgs e)
    {
        StorageService.ClearCache();
        RefreshStorageSizes();
    }

    private void ParentWindow_Activated(object? sender, EventArgs e) =>
        RefreshStorageSizes();

    private void SettingsTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source is TabControl && DownloadsSizeText != null)
            RefreshStorageSizes();
    }
}
