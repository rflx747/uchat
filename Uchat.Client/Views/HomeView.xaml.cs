using System;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using LumioWpf.Services;

namespace LumioWpf.Views;

public partial class HomeView : UserControl
{
    private bool loading;
    private ChatWindow? parentChatWindow;

    public HomeView()
    {
        InitializeComponent();

        Loaded += async (_, _) =>
        {
            if (Window.GetWindow(this) is ChatWindow cw)
            {
                parentChatWindow = cw;
                cw.UnreadCountChanged += OnUnreadCountChanged;
                UnreadCount.Text = cw.TotalUnreadCount.ToString();
            }

            await RefreshHomeAsync();
        };

        Unloaded += (_, _) =>
        {
            if (parentChatWindow != null)
            {
                parentChatWindow.UnreadCountChanged -= OnUnreadCountChanged;
                parentChatWindow = null;
            }
        };
    }

    private void OnUnreadCountChanged(int count)
    {
        UnreadCount.Text = count.ToString();
    }

    private async Task RefreshHomeAsync()
    {
        if (loading)
            return;

        loading = true;

        try
        {
            var username =
                UchatClientService.Instance.CurrentUsername ?? "";

            var name = ProfileView.GetDisplayName(username);

            WelcomeTitle.Text = string.IsNullOrWhiteSpace(name)
                ? "Welcome to Lumio"
                : $"Welcome back, {name}!";

            TodayText.Text = DateTime.Today.ToString(
                "dddd, dd MMMM yyyy",
                CultureInfo.GetCultureInfo("en-GB"));

            UnreadCount.Text = parentChatWindow is not null
                ? parentChatWindow.TotalUnreadCount.ToString()
                : "0";
            EventsCount.Text = "...";
            TasksCount.Text = "...";

            ShowMessage(SchedulePanel, "Loading events...");
            ShowMessage(DeadlinesPanel, "Loading tasks...");

            await LoadEventsAsync();

            if (IsLoaded)
                await LoadTasksAsync();
        }
        finally
        {
            loading = false;
        }
    }

    private async Task LoadEventsAsync()
    {
        try
        {
            var today = DateTime.Today;

            var result = await UchatClientService.Instance.GetEventsAsync(
                today.ToUniversalTime(),
                today.AddDays(1).ToUniversalTime());

            if (!IsLoaded)
                return;

            if (!result.Success || result.Events is null)
            {
                EventsCount.Text = "\u2014";
                ShowMessage(SchedulePanel, "Unable to load events.");
                return;
            }

            var events = result.Events
                .OrderBy(x => x.StartUtc)
                .ToList();

            EventsCount.Text = events.Count.ToString();

            SchedulePanel.Children.Clear();

            if (events.Count == 0)
            {
                ShowMessage(SchedulePanel, "No events today.");
                return;
            }

            foreach (var item in events.Take(3))
            {
                var start = item.StartUtc.ToLocalTime();
                var end = item.EndUtc.ToLocalTime();

                AddSummaryItem(
                    SchedulePanel,
                    item.Title,
                    $"{start:HH:mm} - {end:HH:mm}");
            }

            if (events.Count > 3)
                AddMutedText(
                    SchedulePanel,
                    $"+ {events.Count - 3} more events");
        }
        catch
        {
            EventsCount.Text = "\u2014";
            ShowMessage(SchedulePanel, "Unable to load events.");
        }
    }

    private async Task LoadTasksAsync()
    {
        try
        {
            var result =
                await UchatClientService.Instance.GetTasksAsync();

            if (!IsLoaded)
                return;

            if (!result.Success || result.Tasks is null)
            {
                TasksCount.Text = "\u2014";
                ShowMessage(DeadlinesPanel, "Unable to load tasks.");
                return;
            }

            var tasks = result.Tasks
                .Where(x => !x.Submitted &&
                            x.DueDate.Date >= DateTime.Today)
                .OrderBy(x => x.DueDate)
                .ToList();

            TasksCount.Text = tasks.Count.ToString();

            DeadlinesPanel.Children.Clear();

            if (tasks.Count == 0)
            {
                ShowMessage(DeadlinesPanel, "No upcoming deadlines.");
                return;
            }

            foreach (var item in tasks.Take(3))
            {
                var due = item.DueDate.Date;

                string deadline = due == DateTime.Today
                    ? "Due today"
                    : due == DateTime.Today.AddDays(1)
                        ? "Due tomorrow"
                        : "Due " + due.ToString(
                            "dd MMMM",
                            CultureInfo.GetCultureInfo("en-GB"));

                AddSummaryItem(
                    DeadlinesPanel,
                    item.Title,
                    deadline);
            }

            if (tasks.Count > 3)
                AddMutedText(
                    DeadlinesPanel,
                    $"+ {tasks.Count - 3} more tasks");
        }
        catch
        {
            TasksCount.Text = "\u2014";
            ShowMessage(DeadlinesPanel, "Unable to load tasks.");
        }
    }

    private void AddSummaryItem(
        StackPanel target,
        string title,
        string subtitle)
    {
        var content = new StackPanel();

        var heading = new TextBlock
        {
            Text = title,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        heading.SetResourceReference(
            TextBlock.ForegroundProperty,
            "BrushFFF5F6");

        var detail = new TextBlock
        {
            Text = subtitle,
            FontSize = 12,
            Margin = new Thickness(0, 4, 0, 0)
        };

        detail.SetResourceReference(
            TextBlock.ForegroundProperty,
            "BrushC6A4AD");

        content.Children.Add(heading);
        content.Children.Add(detail);

        var row = new Border
        {
            BorderThickness = new Thickness(3, 0, 0, 0),
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(12, 4, 0, 4),
            Margin = new Thickness(0, 0, 0, 10),
            Child = content
        };

        row.SetResourceReference(
            Border.BorderBrushProperty,
            "Brush900D30");

        target.Children.Add(row);
    }

    private void AddMutedText(StackPanel target, string message)
    {
        var text = new TextBlock
        {
            Text = message,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        };

        text.SetResourceReference(
            TextBlock.ForegroundProperty,
            "BrushC6A4AD");

        target.Children.Add(text);
    }

    private void ShowMessage(StackPanel target, string message)
    {
        target.Children.Clear();
        AddMutedText(target, message);
    }

    private void QuickAccess_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element &&
            element.Tag is string section &&
            Window.GetWindow(this) is ChatWindow window)
        {
            window.NavigateToSection(section);
        }
    }
}
