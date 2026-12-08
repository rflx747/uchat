using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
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

            var messages = new List<string>();

            if (CollectEventReminders(messages))
                SectionAttention?.Invoke("Schedule");

            if (CollectTaskReminders(messages))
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

        var eventsRes = await client.GetEventsAsync(ToUtc(today), ToUtc(today.AddDays(7)));
        if (eventsRes.Success && eventsRes.Events is { } eventList)
        {
            events = eventList;

            bool hasNew = eventList.Any(e => !e.IsMine && !knownEventIds.Contains(e.Id));
            foreach (var e in eventList)
                knownEventIds.Add(e.Id);

            if (eventsLoaded && hasNew)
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

            bool hasNew = taskList.Any(t => t.IsAssigned && !t.Submitted && !knownTaskIds.Contains(t.Id));
            foreach (var t in taskList)
                knownTaskIds.Add(t.Id);

            if (tasksLoaded && hasNew)
                SectionAttention?.Invoke("Tasks");

            tasksLoaded = true;
        }
        else
        {
            ok = false;
        }

        if (ok)
            lastRefreshUtc = DateTime.UtcNow;
    }

    private bool CollectEventReminders(List<string> messages)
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
                messages.Add($"{Label(ev)} starts in {minutes} min ({start:HH:mm})");
                any = true;
            }
            else if (untilStart <= TimeSpan.Zero
                     && now < end
                     && -untilStart <= TimeSpan.FromMinutes(StartGraceMinutes)
                     && fired.Add($"event-start-{ev.Id}-{ev.StartUtc.Ticks}"))
            {
                messages.Add($"{Label(ev)} has started");
                any = true;
            }
        }

        return any;
    }

    private bool CollectTaskReminders(List<string> messages)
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
            messages.Add($"Task due today: \"{task.Title}\"{subject}");
            any = true;
        }

        return any;
    }

    private static string Label(EventDto ev) =>
        ev.ChatId is null
            ? $"Event \"{ev.Title}\""
            : $"Group event \"{ev.Title}\" ({ev.ChatTitle})";

    private void Show(List<string> messages)
    {
        var window = new NotificationWindow(string.Join(Environment.NewLine, messages))
        {
            Topmost = true
        };

        var owner = ownerProvider();
        if (owner is { IsLoaded: true, WindowState: not WindowState.Minimized })
        {
            window.Owner = owner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        window.Show();
    }

    private static DateTime ToUtc(DateTime local) =>
        DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();
}
