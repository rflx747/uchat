using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace LumioWpf.Views;

public partial class ScheduleView : UserControl
{
    private DateTime weekStart;
    private DateTime selectedDate;

    private readonly CultureInfo culture =
        CultureInfo.GetCultureInfo("en-GB");

    public ScheduleView()
    {
        InitializeComponent();

        selectedDate = DateTime.Today;
        weekStart = GetMonday(selectedDate);

        RenderWeek();
        RenderSelectedDay();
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
    RenderSelectedDay();

           CalendarPopup.IsOpen = false;
}

private void Today_Click(object sender, RoutedEventArgs e)
{
    selectedDate = DateTime.Today;
    weekStart = GetMonday(selectedDate);

    RenderWeek();
    RenderSelectedDay();
}
        private void PreviousWeek_Click(object sender, RoutedEventArgs e)
    {
        weekStart = weekStart.AddDays(-7);
        selectedDate = selectedDate.AddDays(-7);

        RenderWeek();
        RenderSelectedDay();
    }

    private void NextWeek_Click(object sender, RoutedEventArgs e)
    {
        weekStart = weekStart.AddDays(7);
        selectedDate = selectedDate.AddDays(7);

        RenderWeek();
        RenderSelectedDay();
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
            RenderSelectedDay();
        }
    }
private void AddEvent_Click(object sender, RoutedEventArgs e)
{
    var dialog = new LumioWpf.AddEventWindow(selectedDate)
    {
        Owner = Window.GetWindow(this)
    };

    dialog.ShowDialog();
}
      private void RenderSelectedDay()
    {
        SelectedDateTitle.Text =
            selectedDate.ToString("dddd, d MMMM", culture);

        EventsPanel.Children.Clear();

        EventCountText.Text = "0 events";

        for (int hour = 0; hour < 24; hour++)
        {
            var row = new Grid
            {
                Height = 56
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

            var slot = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(4)
            };

            slot.SetResourceReference(
                Border.BorderBrushProperty,
                "Brush65303D");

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

