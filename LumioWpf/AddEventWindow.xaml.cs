using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf;

public partial class AddEventWindow : Window
{
    private readonly int? preselectedChatId;

    public DateTime EventDate { get; }

    // Созданное событие (заполняется после успешного создания)
    public EventDto? CreatedEvent { get; private set; }

    // chatId - id группы, которую выбрать в календаре сразу (null - личный календарь)
    // startTime - время начала по умолчанию (по умолчанию 09:00)
    public AddEventWindow(DateTime selectedDate, int? chatId = null, TimeSpan? startTime = null)
    {
        InitializeComponent();

        EventDate = selectedDate.Date;
        preselectedChatId = chatId;

        for (int hour = 0; hour < 24; hour++)
        {
            for (int minute = 0; minute < 60; minute += 15)
            {
                string time = $"{hour:00}:{minute:00}";

                StartTimeInput.Items.Add(time);
                EndTimeInput.Items.Add(time);
            }
        }

        var start = startTime ?? TimeSpan.FromHours(9);
        var end = start + TimeSpan.FromHours(1);
        if (end >= TimeSpan.FromDays(1))
            end = new TimeSpan(23, 59, 0);

        StartTimeInput.Text = FormatTime(start);
        EndTimeInput.Text = FormatTime(end);

        Loaded += async (_, _) =>
        {
            EventNameInput.Focus();
            await LoadGroupsAsync();
        };
    }

    private static string FormatTime(TimeSpan time) =>
        $"{(int)time.TotalHours:00}:{time.Minutes:00}";

    // Групповой календарь можно выбрать из своих групп
    private async Task LoadGroupsAsync()
    {
        var res = await UchatClientService.Instance.GetMyGroupsAsync();
        if (!res.Success || res.Groups is null)
            return;

        foreach (var group in res.Groups)
        {
            var item = new ComboBoxItem { Content = group.Title, Tag = group.ChatId };
            EventGroupInput.Items.Add(item);

            if (group.ChatId == preselectedChatId)
            {
                // Открыто из группового чата - сразу выбираем календарь этой группы
                CalendarTypeInput.SelectedIndex = 1;
                EventGroupInput.SelectedItem = item;
            }
        }
    }

    private static bool TryParseTime(string text, out TimeSpan time)
    {
        time = default;

        if (!DateTime.TryParseExact(text.Trim(), "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return false;

        time = parsed.TimeOfDay;
        return true;
    }

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "Create event", MessageBoxButton.OK, MessageBoxImage.Warning);

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        string title = EventNameInput.Text.Trim();
        if (title.Length == 0)
        {
            ShowError("Enter an event name.");
            return;
        }

        if (!TryParseTime(StartTimeInput.Text, out var startTime) ||
            !TryParseTime(EndTimeInput.Text, out var endTime))
        {
            ShowError("Enter time as HH:mm, for example 09:30.");
            return;
        }

        var start = DateTime.SpecifyKind(EventDate + startTime, DateTimeKind.Local);
        var end = DateTime.SpecifyKind(EventDate + endTime, DateTimeKind.Local);

        if (end <= start)
        {
            ShowError("End time must be after start time.");
            return;
        }

        // Personal calendar (индекс 0) -> ChatId = null, Group calendar (индекс 1) -> выбранная группа
        int? chatId = null;
        if (CalendarTypeInput.SelectedIndex == 1)
        {
            chatId = (EventGroupInput.SelectedItem as ComboBoxItem)?.Tag as int?;
            if (chatId is null)
            {
                ShowError("Select a group.");
                return;
            }
        }

        string? description = string.IsNullOrWhiteSpace(DescriptionInput.Text)
            ? null
            : DescriptionInput.Text.Trim();

        CreateButton.IsEnabled = false;

        var res = await UchatClientService.Instance.CreateEventAsync(
            title, description, start.ToUniversalTime(), end.ToUniversalTime(), chatId);

        CreateButton.IsEnabled = true;

        if (!res.Success)
        {
            ShowError(res.ErrorMessage ?? "Could not create event.");
            return;
        }

        CreatedEvent = res.Event;
        DialogResult = true;
    }
}
