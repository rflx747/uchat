using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf.Views;

public partial class ScheduleView : UserControl
{
    private DateTime weekStart;
    private DateTime selectedDate;
    private List<EventDto> events = new();

    private readonly CultureInfo culture =
        CultureInfo.GetCultureInfo("en-GB");

    public ScheduleView()
    {
        InitializeComponent();

        selectedDate = DateTime.Today;
        weekStart = GetMonday(selectedDate);

        RenderWeek();
        _ = ShowSelectedDayAsync();
    }

    private static DateTime GetMonday(DateTime date)
    {
        int offset = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-offset);
    }
private void OpenCalendar_Click(object sender, RoutedEventArgs e)
{
    QuickCalendar.DisplayDate = selectedDate;
    CalendarPopup.IsOpen = true;
}

private void QuickCalendar_SelectedDateChanged(
    object sender, SelectionChangedEventArgs e)
{
    if (QuickCalendar.SelectedDate is not DateTime date)
        return;

    selectedDate = date.Date;
    weekStart = GetMonday(selectedDate);

    RenderWeek();
    _ = ShowSelectedDayAsync();

           CalendarPopup.IsOpen = false;
}

private void Today_Click(object sender, RoutedEventArgs e)
{
    selectedDate = DateTime.Today;
    weekStart = GetMonday(selectedDate);

    RenderWeek();
    _ = ShowSelectedDayAsync();
}
        private void PreviousWeek_Click(object sender, RoutedEventArgs e)
    {
        weekStart = weekStart.AddDays(-7);
        selectedDate = selectedDate.AddDays(-7);

        RenderWeek();
        _ = ShowSelectedDayAsync();
    }

    private void NextWeek_Click(object sender, RoutedEventArgs e)
    {
        weekStart = weekStart.AddDays(7);
        selectedDate = selectedDate.AddDays(7);

        RenderWeek();
        _ = ShowSelectedDayAsync();
    }

    private void RenderWeek()
    {
        WeekDaysPanel.Children.Clear();

        DateTime weekEnd = weekStart.AddDays(6);

        WeekTitle.Text =
            weekStart.Year == weekEnd.Year
                ? $"{weekStart.ToString("d MMM", culture)} – " +
                  $"{weekEnd.ToString("d MMM yyyy", culture)}"
                : $"{weekStart.ToString("d MMM yyyy", culture)} – " +
                  $"{weekEnd.ToString("d MMM yyyy", culture)}";

        for (int day = 0; day < 7; day++)
        {
            DateTime date = weekStart.AddDays(day);
            bool isSelected = date.Date == selectedDate.Date;

            var button = new Button
            {
                Style = (Style)FindResource("DayButtonStyle"),
                Tag = date,
                ToolTip = date.ToString("dddd, d MMMM yyyy", culture)
            };

            var panel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var dayName = new TextBlock
            {
                Text = date.ToString("ddd", culture),
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var dayNumber = new TextBlock
            {
                Text = date.Day.ToString(),
               FontSize = 26,
FontWeight = FontWeights.Light,
HorizontalAlignment = HorizontalAlignment.Center,
Margin = new Thickness(0, 3, 0, 0)
            };

            if (isSelected)
            {
                button.SetResourceReference(
                    Control.BackgroundProperty,
                    "Brush900D30");

                button.SetResourceReference(
                    Control.BorderBrushProperty,
                    "Brush900D30");

                dayName.Foreground = Brushes.White;
                dayNumber.Foreground = Brushes.White;
            }
            else
            {
                button.SetResourceReference(
                    Control.BackgroundProperty,
                    "Brush26060D");

                button.SetResourceReference(
                    Control.BorderBrushProperty,
                    "Brush65303D");

                dayName.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    "BrushC6A4AD");

                dayNumber.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    "BrushFFF5F6");
            }

            panel.Children.Add(dayName);
            panel.Children.Add(dayNumber);

            button.Content = panel;
            button.Click += Day_Click;

            WeekDaysPanel.Children.Add(button);
        }
    }

    private void Day_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button &&
            button.Tag is DateTime date)
        {
            selectedDate = date;

            RenderWeek();
            _ = ShowSelectedDayAsync();
        }
    }
private async void AddEvent_Click(object sender, RoutedEventArgs e)
{
    var now = DateTime.Now;
    var start = selectedDate.Date == now.Date
        ? now.Date.AddHours(Math.Min(now.Hour + 1, 23))
        : selectedDate.Date.AddHours(9);

    await ShowAddEventDialogAsync(start);
}

// Клик по часу в расписании - создать событие на это время
private async void Slot_Click(object sender, MouseButtonEventArgs e)
{
    if (sender is FrameworkElement { Tag: DateTime start })
        await ShowAddEventDialogAsync(start);
}

private async Task ShowAddEventDialogAsync(DateTime start)
{
    var dialog = new AddEventWindow(start.Date, null, start.TimeOfDay)
    {
        Owner = Window.GetWindow(this)
    };

    // Само создание (запрос на сервер) выполняет окно
    if (dialog.ShowDialog() != true || dialog.CreatedEvent is not { } created)
        return;

    // Переходим на день созданного события, чтобы сразу его увидеть
    selectedDate = created.StartUtc.ToLocalTime().Date;
    weekStart = GetMonday(selectedDate);

    RenderWeek();
    await ShowSelectedDayAsync();
}

private async Task DeleteEventAsync(int id)
{
    var res = await UchatClientService.Instance.DeleteEventAsync(id);
    if (!res.Success)
    {
        LumioWpf.NotificationWindow.Show(Window.GetWindow(this), res.ErrorMessage ?? "Could not delete event.", "Event");
        return;
    }

    await ShowSelectedDayAsync();
}

private static DateTime ToUtc(DateTime local) =>
    DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();

// Показывает выбранный день и подгружает его события с сервера
private async Task ShowSelectedDayAsync()
{
    var date = selectedDate.Date;

    events = new List<EventDto>();
    RenderSelectedDay();

    var res = await UchatClientService.Instance.GetEventsAsync(ToUtc(date), ToUtc(date.AddDays(1)));

    // Пока шёл запрос, пользователь мог выбрать другой день - тогда ответ не нужен
    if (date != selectedDate.Date)
        return;

    events = res.Success && res.Events is not null ? res.Events : new List<EventDto>();
    RenderSelectedDay();
}

// Карточка события в дизайне приложения (CreateEventCard из ScheduleView.Events.cs)
private Border BuildEventCard(EventDto ev)
{
    var start = ev.StartUtc.ToLocalTime();
    var end = ev.EndUtc.ToLocalTime();

    // Групповое событие видят все участники, но удалить его может только автор
    var card = CreateEventCard(
        ev.Title,
        start.ToString("HH:mm"),
        end.ToString("HH:mm"),
        ev.ChatId is null ? null : (ev.ChatTitle ?? "Group"),
        ev.IsMine ? () => _ = DeleteEventAsync(ev.Id) : null);

    string tooltip = ev.Title;
    if (ev.ChatId is not null)
        tooltip += $"\nGroup: {ev.ChatTitle}\nCreated by: {ev.CreatorName}";
    if (!string.IsNullOrWhiteSpace(ev.Description))
        tooltip += $"\n{ev.Description}";
    card.ToolTip = tooltip;

    // Чтобы клик по событию не открывал создание нового
    card.MouseLeftButtonUp += (_, e) => e.Handled = true;

    return card;
}

    private void RenderSelectedDay()
    {
        SelectedDateTitle.Text =
            selectedDate.ToString("dddd, d MMMM", culture);

        EventsPanel.Children.Clear();

        EventCountText.Text = events.Count == 1 ? "1 event" : $"{events.Count} events";

        var dayStart = selectedDate.Date;

        for (int hour = 0; hour < 24; hour++)
        {
            var row = new Grid
            {
                MinHeight = 56
            };

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(65)
                });

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star)
                });

            var time = new TextBlock
            {
                Text = $"{hour:00}:00",
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 0, 0)
            };

            time.SetResourceReference(
                TextBlock.ForegroundProperty,
                "BrushC6A4AD");

            // События, которые начинаются в этот час (начавшиеся накануне показываем в 00:00)
            var eventsInHour = new StackPanel { Margin = new Thickness(6, 4, 6, 1) };

            foreach (var ev in events)
            {
                var evStart = ev.StartUtc.ToLocalTime();
                int startHour = evStart < dayStart ? 0 : evStart.Hour;

                if (startHour == hour)
                    eventsInHour.Children.Add(BuildEventCard(ev));
            }

            var slot = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(4),
                Tag = dayStart.AddHours(hour),
                Child = eventsInHour
            };

            slot.SetResourceReference(
                Border.BorderBrushProperty,
                "Brush65303D");

            slot.MouseLeftButtonUp += Slot_Click;

            slot.MouseEnter += (_, _) =>
            {
                slot.SetResourceReference(
                    Border.BackgroundProperty,
                    "Brush381019");
            };

            slot.MouseLeave += (_, _) =>
            {
                slot.Background = Brushes.Transparent;
            };

            Grid.SetColumn(time, 0);
            Grid.SetColumn(slot, 1);

            row.Children.Add(time);
            row.Children.Add(slot);

            EventsPanel.Children.Add(row);
        }
    }
}
