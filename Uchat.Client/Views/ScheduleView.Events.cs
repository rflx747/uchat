using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LumioWpf.Views;

public partial class ScheduleView
{
    public Border CreateEventCard(
        string title,
        string startTime,
        string endTime,
        string? groupName,
        Action? onDelete = null)
    {
        bool isGroup = !string.IsNullOrWhiteSpace(groupName);

        var card = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 4, 8, 4)
        };

        card.SetResourceReference(
            Border.BackgroundProperty,
            isGroup ? "Brush381019" : "Brush591426");

        card.SetResourceReference(
            Border.BorderBrushProperty,
            isGroup ? "BrushA53C57" : "Brush65303D");

        var layout = new Grid();

        layout.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(5) });

        layout.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });

        var accent = new Border
        {
            CornerRadius = new CornerRadius(2)
        };

        accent.SetResourceReference(
            Border.BackgroundProperty,
            isGroup ? "BrushF04B70" : "Brush900D30");

        var panel = new StackPanel
        {
            Margin = new Thickness(12, 0, 0, 0)
        };

        var heading = new TextBlock
        {
            Text = title,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };

        heading.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushFFF5F6");

        var time = new TextBlock
        {
            Text = $"{startTime} - {endTime}",
            FontSize = 12,
            Margin = new Thickness(0, 4, 0, 0)
        };

        time.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushC6A4AD");

        var category = new TextBlock
        {
            Text = isGroup
                ? $"Group event: {groupName}"
                : "Personal event",
            FontSize = 12,
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };

        category.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushFFF5F6");

        panel.Children.Add(heading);
        panel.Children.Add(time);
        panel.Children.Add(category);

        Grid.SetColumn(panel, 1);

        layout.Children.Add(accent);
        layout.Children.Add(panel);
        card.Child = layout;

        var menu = new ContextMenu
        {
            MinWidth = 160,
            Padding = new Thickness(5)
        };

        menu.SetResourceReference(
            Control.BackgroundProperty, "Brush26060D");

        menu.SetResourceReference(
            Control.BorderBrushProperty, "Brush65303D");

        var delete = new MenuItem
        {
            Header = "Delete event"
        };

        delete.SetResourceReference(
            Control.ForegroundProperty, "BrushF04B70");

        delete.Click += (_, _) =>
            ShowDeleteEventDialog(title, onDelete);

        menu.Items.Add(delete);
        card.ContextMenu = menu;

        return card;
    }

    private void ShowDeleteEventDialog(
        string title, Action? onDelete)
    {
        var panel = new StackPanel();

        var heading = new TextBlock
        {
            Text = "Delete event?",
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 16)
        };

        heading.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushFFF5F6");

        var description = new TextBlock
        {
            Text = $"Are you sure you want to delete {title}?",
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap
        };

        description.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushFFF5F6");

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 24, 0, 0)
        };

        var cancel = new Button
        {
            Content = "Cancel",
            Style = (Style)FindResource("PlannerButtonStyle"),
            Width = 100,
            Height = 38,
            IsCancel = true,
            Margin = new Thickness(0, 0, 8, 0)
        };

        var delete = new Button
        {
            Content = "Delete",
            Style = (Style)FindResource("PlannerButtonStyle"),
            Width = 100,
            Height = 38,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(
                Color.FromRgb(181, 22, 64)),
            IsEnabled = onDelete != null
        };

        row.Children.Add(cancel);
        row.Children.Add(delete);

        panel.Children.Add(heading);
        panel.Children.Add(description);
        panel.Children.Add(row);

        var border = new Border
        {
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24),
            Child = panel
        };

        border.SetResourceReference(
            Border.BackgroundProperty, "Brush26060D");

        border.SetResourceReference(
            Border.BorderBrushProperty, "Brush65303D");

        var dialog = new Window
        {
            Owner = Window.GetWindow(this),
            Title = "Delete event",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            WindowStartupLocation =
                WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = border
        };

        delete.Click += (_, _) =>
        {
            dialog.Close();
            onDelete?.Invoke();
        };

        dialog.ShowDialog();
    }
}
