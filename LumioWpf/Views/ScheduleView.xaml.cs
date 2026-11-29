using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LumioWpf.Views;

public partial class ScheduleView : UserControl
{
    private DateTime weekStart;

    public ScheduleView()
    {
        InitializeComponent();
        weekStart = GetMonday(DateTime.Today);
        RenderCalendar();
        Loaded += (_, _) => CalendarScroll.ScrollToVerticalOffset(288);
    }

    private static DateTime GetMonday(DateTime date)
    {
        int offset = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-offset);
    }

    private void Today_Click(object sender, RoutedEventArgs e)
    {
        weekStart = GetMonday(DateTime.Today);
        RenderCalendar();
        Loaded += (_, _) => CalendarScroll.ScrollToVerticalOffset(288);
    }

    private void PreviousWeek_Click(object sender, RoutedEventArgs e)
    {
        weekStart = weekStart.AddDays(-7);
        RenderCalendar();
    }

    private void NextWeek_Click(object sender, RoutedEventArgs e)
    {
        weekStart = weekStart.AddDays(7);
        RenderCalendar();
    }

    private void RenderCalendar()
    {
        CalendarGrid.Children.Clear();
        CalendarGrid.RowDefinitions.Clear();
        CalendarGrid.ColumnDefinitions.Clear();

        var culture = CultureInfo.GetCultureInfo("en-GB");

        WeekTitle.Text =
            weekStart.ToString("dd MMM", culture) +
            " - " +
            weekStart.AddDays(6).ToString("dd MMM yyyy", culture);

        CalendarGrid.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(65)
            });

        for (int day = 0; day < 7; day++)
        {
            CalendarGrid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star)
                });
        }

        CalendarGrid.RowDefinitions.Add(
            new RowDefinition
            {
                Height = new GridLength(70)
            });

        for (int hour = 0; hour < 24; hour++)
        {
            CalendarGrid.RowDefinitions.Add(
                new RowDefinition
                {
                    Height = new GridLength(48)
                });
        }

        for (int day = 0; day < 7; day++)
        {
            DateTime date = weekStart.AddDays(day);
            bool isToday = date == DateTime.Today;

            var panel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var dayName = new TextBlock
            {
                Text = date.ToString("ddd", culture),
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            dayName.SetResourceReference(
                TextBlock.ForegroundProperty,
                "BrushC6A4AD");

            var dateNumber = new TextBlock
            {
                Text = date.Day.ToString(),
                FontSize = 22,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var circle = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Child = dateNumber,
                Margin = new Thickness(0, 4, 0, 0)
            };

            if (isToday)
            {
                circle.SetResourceReference(
                    Border.BackgroundProperty,
                    "Brush900D30");

                dateNumber.Foreground = Brushes.White;
            }
            else
            {
                dateNumber.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    "BrushFFF5F6");
            }

            panel.Children.Add(dayName);
            panel.Children.Add(circle);

            var header = CreateCell();
            header.Child = panel;

            Grid.SetColumn(header, day + 1);
            CalendarGrid.Children.Add(header);
        }

        for (int hour = 0; hour < 24; hour++)
        {
            int row = hour + 1;

            var time = new TextBlock
            {
                Text = $"{hour:00}:00",
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 0, 0)
            };

            time.SetResourceReference(
                TextBlock.ForegroundProperty,
                "BrushC6A4AD");

            Grid.SetRow(time, row);
            CalendarGrid.Children.Add(time);

            for (int day = 0; day < 7; day++)
            {
                var cell = CreateCell();

                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, day + 1);

                CalendarGrid.Children.Add(cell);
            }
        }
    }

    private static Border CreateCell()
    {
        var border = new Border
        {
            BorderThickness = new Thickness(0, 0, 1, 1),
            Background = Brushes.Transparent
        };

        border.SetResourceReference(
            Border.BorderBrushProperty,
            "Brush65303D");

        return border;
    }
}
