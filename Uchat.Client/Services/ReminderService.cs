using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using LumioWpf.Views;
using Uchat.Shared.Contracts;

namespace LumioWpf.Services;

public sealed class ReminderService : IDisposable
{
    private const int ReminderMinutes = 10;
    private const int StartGraceMinutes = 5;

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(2);

    private readonly DispatcherTimer timer = new() { Interval = TickInterval };
    private readonly Func<Window?> ownerProvider;
    private readonly HashSet<string> fired = new();
    private readonly HashSet<int> knownEventIds = new();
    private readonly HashSet<int> knownTaskIds = new();

    private List<EventDto> events = new();
    private List<TaskItemDto> tasks = new();
    private DateTime lastRefreshUtc = DateTime.MinValue;
    private bool eventsLoaded;
    private bool tasksLoaded;
    private bool busy;

    private static bool AllowEventReminders(LocalSettings s) =>
        s.Events && (!s.Study || s.KeepCalendar);

    private static bool AllowTaskReminders(LocalSettings s) =>
        s.Tasks && (!s.Study || s.KeepTasks);

    public event Action<string>? SectionAttention;

    public ReminderService(Func<Window?> ownerProvider)
    {
        this.ownerProvider = ownerProvider;
        timer.Tick += async (_, _) => await TickAsync();
    }

    public void Start()
    {
        timer.Start();
        _ = TickAsync();
    }

    public void Dispose() => timer.Stop();

    private async Task TickAsync()
    {
        if (busy)
            return;

        busy = true;

        try
        {
            if (DateTime.UtcNow - lastRefreshUtc >= RefreshInterval)
                await RefreshAsync();

            var settings = LocalSettings.Current;
            var messages = new List<(string Title, string Text)>();

            if (AllowEventReminders(settings) && CollectEventReminders(messages))
                SectionAttention?.Invoke("Schedule");

            if (AllowTaskReminders(settings) && CollectTaskReminders(messages))
                SectionAttention?.Invoke("Tasks");

            if (messages.Count > 0)
                Show(messages);
        }
        finally
        {
            busy = false;
        }
    }

    private async Task RefreshAsync()
    {
        var client = UchatClientService.Instance;
        var today = DateTime.Today;
        bool ok = true;
        var settings = LocalSettings.Current;

        var eventsRes = await client.GetEventsAsync(ToUtc(today), ToUtc(today.AddDays(7)));
        if (eventsRes.Success && eventsRes.Events is { } eventList)
        {
            events = eventList;

            bool hasNew = eventList.Any(e => !e.IsMine && !knownEventIds.Contains(e.Id));
            foreach (var e in eventList)
                knownEventIds.Add(e.Id);

            if (eventsLoaded && hasNew && AllowEventReminders(settings))
                SectionAttention?.Invoke("Schedule");

            eventsLoaded = true;
        }
        else
        {
            ok = false;
        }

        var tasksRes = await client.GetTasksAsync();
        if (tasksRes.Success && tasksRes.Tasks is { } taskList)
        {
            tasks = taskList;

            var fresh = taskList
                .Where(t => t.IsAssigned && !t.Submitted && !knownTaskIds.Contains(t.Id))
                .ToList();
            foreach (var t in taskList)
                knownTaskIds.Add(t.Id);

            if (tasksLoaded && fresh.Count > 0 && AllowTaskReminders(settings))
            {
                SectionAttention?.Invoke("Tasks");

                var lines = fresh.Select(t =>
                {
                    string subject = string.IsNullOrWhiteSpace(t.Subject) ? "" : $" ({t.Subject})";
                    return ("New task", $"\"{t.Title}\"{subject}");
                });

                Show(lines.ToList());
            }

            tasksLoaded = true;
        }
        else
        {
            ok = false;
        }

        if (ok)
            lastRefreshUtc = DateTime.UtcNow;
    }

    private bool CollectEventReminders(List<(string Title, string Text)> messages)
    {
        bool any = false;
        var now = DateTime.Now;

        foreach (var ev in events)
        {
            var start = ev.StartUtc.ToLocalTime();
            var end = ev.EndUtc.ToLocalTime();
            var untilStart = start - now;

            if (untilStart > TimeSpan.Zero
                && untilStart <= TimeSpan.FromMinutes(ReminderMinutes)
                && fired.Add($"event-soon-{ev.Id}-{ev.StartUtc.Ticks}"))
            {
                int minutes = Math.Max(1, (int)Math.Ceiling(untilStart.TotalMinutes));
                messages.Add(("Upcoming event", $"{Label(ev)} starts in {minutes} min ({start:HH:mm})"));
                any = true;
            }
            else if (untilStart <= TimeSpan.Zero
                     && now < end
                     && -untilStart <= TimeSpan.FromMinutes(StartGraceMinutes)
                     && fired.Add($"event-start-{ev.Id}-{ev.StartUtc.Ticks}"))
            {
                messages.Add(("Event started", $"{Label(ev)} has started"));
                any = true;
            }
        }

        return any;
    }

    private bool CollectTaskReminders(List<(string Title, string Text)> messages)
    {
        bool any = false;
        var today = DateTime.Today;

        foreach (var task in tasks)
        {
            if (task.Submitted || task.DueDate.Date != today)
                continue;

            if (!fired.Add($"task-due-{task.Id}-{today:yyyyMMdd}"))
                continue;

            string subject = string.IsNullOrWhiteSpace(task.Subject) ? "" : $" ({task.Subject})";
            messages.Add(("Task due today", $"\"{task.Title}\"{subject}"));
            any = true;
        }

        return any;
    }

    private static string Label(EventDto ev) =>
        ev.ChatId is null
            ? $"Event \"{ev.Title}\""
            : $"Group event \"{ev.Title}\" ({ev.ChatTitle})";

    private void Show(List<(string Title, string Text)> messages)
    {
        foreach (var (title, text) in messages)
        {
            NotificationLog.Add(NotificationKind.Study, $"{title}: {text}");

            if (!IsDoNotDisturb)
                ShowToast(ownerProvider(), title, text);
        }
    }

    public static void ShowNotice(Window? owner, string title, string text, NotificationKind kind)
    {
        NotificationLog.Add(kind, $"{title}: {text}");

        if (!IsDoNotDisturb)
            ShowToast(owner, title, text);
    }

    private static bool IsDoNotDisturb =>
        UchatClientService.Instance.CurrentStatus == UserStatus.DoNotDisturb;

    public static async Task ShowAllAsync(Window? owner)
    {
        var settings = LocalSettings.Current;
        bool allowEvents = AllowEventReminders(settings);
        bool allowTasks = AllowTaskReminders(settings);

        if (!allowEvents && !allowTasks)
        {
            ShowToast(owner, "Reminders", "All reminders are turned off");
            return;
        }

        var client = UchatClientService.Instance;
        var today = DateTime.Today;
        var now = DateTime.Now;
        var lines = new List<string>();

        if (allowEvents)
        {
            var eventsRes = await client.GetEventsAsync(ToUtc(today), ToUtc(today.AddDays(7)));
            if (eventsRes.Success && eventsRes.Events is { } eventList)
            {
                foreach (var ev in eventList.OrderBy(e => e.StartUtc))
                {
                    var start = ev.StartUtc.ToLocalTime();
                    var end = ev.EndUtc.ToLocalTime();

                    if (end <= now)
                        continue;

                    string when = start.Date == today ? $"{start:HH:mm}" : $"{start:dd.MM HH:mm}";
                    lines.Add(start <= now
                        ? $"{Label(ev)} has started"
                        : $"{Label(ev)} starts at {when}");
                }
            }
        }

        if (allowTasks)
        {
            var tasksRes = await client.GetTasksAsync();
            if (tasksRes.Success && tasksRes.Tasks is { } taskList)
            {
                foreach (var task in taskList.OrderBy(t => t.DueDate))
                {
                    if (task.Submitted || task.DueDate.Date < today || task.DueDate.Date > today.AddDays(7))
                        continue;

                    string subject = string.IsNullOrWhiteSpace(task.Subject) ? "" : $" ({task.Subject})";
                    string due = task.DueDate.Date == today ? "Task due today" : $"Task due {task.DueDate:dd.MM}";
                    lines.Add($"{due}: \"{task.Title}\"{subject}");
                }
            }
        }

        const int maxLines = 8;
        if (lines.Count > maxLines)
        {
            int rest = lines.Count - maxLines;
            lines = lines.Take(maxLines).ToList();
            lines.Add($"...and {rest} more");
        }

        if (lines.Count == 0)
            lines.Add("No reminders");

        ShowToast(owner, "Reminders", string.Join(Environment.NewLine, lines));
    }

    private static void ShowToast(Window? owner, string title, string text)
    {
        if (LocalSettings.Current.Sounds)
            NotificationSoundService.Play();

        if (owner is { IsLoaded: true, WindowState: not WindowState.Minimized })
        {
            LumioToast.Show(owner, title, text);
            return;
        }

        var window = new NotificationWindow($"{title}{Environment.NewLine}{text}")
        {
            Topmost = true,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };

        window.Show();
    }

    private static DateTime ToUtc(DateTime local) =>
        DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();
}
