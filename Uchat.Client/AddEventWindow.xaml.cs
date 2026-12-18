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

    private readonly DatePicker eventDateInput;

    public DateTime EventDate => eventDateInput.SelectedDate?.Date ?? DateTime.Today;

    public EventDto? CreatedEvent { get; private set; }

    public AddEventWindow(DateTime selectedDate, int? chatId = null, TimeSpan? startTime = null)
    {
        InitializeComponent();

        preselectedChatId = chatId;
        eventDateInput = EnsureDateInput(selectedDate.Date);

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

    private DatePicker EnsureDateInput(DateTime initial)
    {
        if (FindName("EventDateInput") is DatePicker existing)
        {
            existing.SelectedDate ??= initial;
            return existing;
        }

        var picker = new DatePicker
        {
            SelectedDate = initial,
            Height = 40,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 16),
            VerticalContentAlignment = VerticalAlignment.Center,
            Language = System.Windows.Markup.XmlLanguage.GetLanguage("en-GB")
        };
        picker.SetResourceReference(Control.BackgroundProperty, "Brush26060D");
        picker.SetResourceReference(Control.ForegroundProperty, "BrushFFF5F6");
        picker.SetResourceReference(Control.BorderBrushProperty, "Brush65303D");

        var label = new TextBlock { Text = "Date" };
        if (TryFindResource("FieldLabelStyle") is Style labelStyle)
            label.Style = labelStyle;

        if (StartTimeInput.Parent is StackPanel startPanel &&
            startPanel.Parent is Grid timeGrid &&
            timeGrid.Parent is StackPanel form)
        {
            int index = form.Children.IndexOf(timeGrid);
            form.Children.Insert(index, picker);
            form.Children.Insert(index, label);
        }

        return picker;
    }

    private static string FormatTime(TimeSpan time) =>
        $"{(int)time.TotalHours:00}:{time.Minutes:00}";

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
        NotificationWindow.Show(this, message, "Create event");

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        string title = EventNameInput.Text.Trim();
        if (title.Length == 0)
        {
            ShowError("Enter an event name.");
            return;
        }

        if (eventDateInput.SelectedDate is null)
        {
            ShowError("Select a date.");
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
