using System.Windows;
using System.Windows.Controls;
using LumioWpf.Themes;

namespace LumioWpf.Views;

public partial class SettingsView : UserControl
{
    private static bool messages = true;
    private static bool groups = true;
    private static bool sounds = true;
    private static bool events = true;
    private static bool tasks = true;
    private static bool preview = true;
    private static bool study = false;
    private static bool mutePersonal = true;
    private static bool keepCalendar = true;
    private static bool keepTasks = true;

    public SettingsView()
    {
        InitializeComponent();

        MessageNotifications.IsChecked = messages;
        GroupNotifications.IsChecked = groups;
        NotificationSounds.IsChecked = sounds;
        EventReminders.IsChecked = events;
        TaskReminders.IsChecked = tasks;
        MessagePreview.IsChecked = preview;
        StudyMode.IsChecked = study;
        MutePersonal.IsChecked = mutePersonal;
        KeepCalendar.IsChecked = keepCalendar;
        KeepTasks.IsChecked = keepTasks;

        Loaded += (_, _) => RefreshThemeCards();

        LayoutUpdated += (_, _) =>
        {
            string expected = ThemeManager.IsLight ? "Active" : "Select";

            if (LightThemeState.Text != expected)
                RefreshThemeCards();
        };

        Unloaded += (_, _) =>
        {
            messages = MessageNotifications.IsChecked == true;
            groups = GroupNotifications.IsChecked == true;
            sounds = NotificationSounds.IsChecked == true;
            events = EventReminders.IsChecked == true;
            tasks = TaskReminders.IsChecked == true;
            preview = MessagePreview.IsChecked == true;
            study = StudyMode.IsChecked == true;
            mutePersonal = MutePersonal.IsChecked == true;
            keepCalendar = KeepCalendar.IsChecked == true;
            keepTasks = KeepTasks.IsChecked == true;
        };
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

        LightThemeState.Text = light ? "Active" : "Select";
        DarkThemeState.Text = light ? "Select" : "Active";

        LightThemeCard.SetResourceReference(
            Border.BorderBrushProperty,
            light ? "Brush900D30" : "Brush65303D");

        DarkThemeCard.SetResourceReference(
            Border.BorderBrushProperty,
            light ? "Brush65303D" : "Brush900D30");
    }

    private void RefreshIndicator()
    {
        if (Window.GetWindow(this) is ChatWindow window)
            window.RefreshThemeIndicator();
    }

    private void PreviewNotification_Click(object sender, RoutedEventArgs e)
    {
        LumioToast.Show(
            Window.GetWindow(this),
            "New message",
            "This is a notification preview.");
    }

    private void PreviewReminder_Click(object sender, RoutedEventArgs e)
    {
        LumioToast.Show(
            Window.GetWindow(this),
            "Upcoming event",
            "This is a reminder preview.");
    }
}