using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using LumioWpf.Services;
using LumioWpf.Themes;
using Microsoft.Win32;

namespace LumioWpf.Views;

public partial class SettingsView : UserControl
{
    private readonly LocalSettings preferences = LocalSettings.Current;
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

        UpdateStudyControls();
        LoadWallpaperSettings();

        Loaded += (_, _) => RefreshThemeCards();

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
            preferences.Sounds = NotificationSounds.IsChecked == true;
            preferences.Events = EventReminders.IsChecked == true;
            preferences.Tasks = TaskReminders.IsChecked == true;
            preferences.Preview = MessagePreview.IsChecked == true;
            preferences.Study = StudyMode.IsChecked == true;
            preferences.MutePersonal = MutePersonal.IsChecked == true;
            preferences.KeepCalendar = KeepCalendar.IsChecked == true;
            preferences.KeepTasks = KeepTasks.IsChecked == true;

            UpdateStudyControls();

            preferences.Save();
        }

        var controls = new System.Windows.Controls.Primitives.ToggleButton[]
        {
            MessageNotifications,
            GroupNotifications,
            NotificationSounds,
            EventReminders,
            TaskReminders,
            MessagePreview,
            StudyMode,
            MutePersonal,
            KeepCalendar,
            KeepTasks
        };

        foreach (var control in controls)
        {
            control.Checked += (_, _) => SavePreferences();
            control.Unchecked += (_, _) => SavePreferences();
        }

        Unloaded += (_, _) => SavePreferences();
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
}
