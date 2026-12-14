using LumioWpf.Services;
using System.Windows;
using System.Windows.Controls;
using LumioWpf.Themes;

namespace LumioWpf.Views;

public partial class SettingsView : UserControl
{
    private readonly LocalSettings preferences = LocalSettings.Current;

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

        Loaded += (_, _) => RefreshThemeCards();

        LayoutUpdated += (_, _) =>
        {
            string expected = ThemeManager.IsLight ? "Active" : "Select";

            if (LightThemeState.Text != expected)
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
        bool light = ThemeManager.IsLight;

        LightThemeState.Text =
            light ? "Active" : "Select";

        DarkThemeState.Text =
            !light ? "Active" : "Select";

        LightThemeCard.SetResourceReference(
            Border.BorderBrushProperty,
            light ? "Brush900D30" : "Brush65303D");

        DarkThemeCard.SetResourceReference(
            Border.BorderBrushProperty,
            !light ? "Brush900D30" : "Brush65303D");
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
    }

    private void UpdateStudyControls()
    {
        bool enabled = StudyMode.IsChecked == true;
        MutePersonal.IsEnabled = enabled;
        KeepCalendar.IsEnabled = enabled;
        KeepTasks.IsEnabled = enabled;
    }
}
