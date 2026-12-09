using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LumioWpf.Views;

public static class LumioToast
{
    private static readonly System.Collections.Generic.List<Window> open = new();

    public static void Show(Window? owner, string title, string message)
    {
        if (owner == null)
            return;

        var toast = new Window
        {
            Owner = owner,
            Style = null,
            MinWidth = 240,
            MaxWidth = 420,
            MinHeight = 0,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual
        };

        var grid = new Grid();

        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(38)
        });

        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star)
        });

        var icon = new SymbolIcon
        {
            Symbol = SymbolRegular.Alert24,
            FontSize = 25,
            VerticalAlignment = VerticalAlignment.Top
        };

        icon.SetResourceReference(
            Control.ForegroundProperty, "BrushF04B70");

        grid.Children.Add(icon);

        var panel = new StackPanel();
        Grid.SetColumn(panel, 1);

        var heading = new TextBlock
        {
            Text = title,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };

        heading.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushFFF5F6");

        var description = new TextBlock
        {
            Text = message,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        };

        description.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushC6A4AD");

        panel.Children.Add(heading);
        panel.Children.Add(description);
        grid.Children.Add(panel);

        var border = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18),
            BorderThickness = new Thickness(1),
            Child = grid,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = System.Windows.Input.Cursors.Hand
        };

        border.SetResourceReference(
            Border.BackgroundProperty, "Brush381019");

        border.SetResourceReference(
            Border.BorderBrushProperty, "BrushA53C57");

        toast.Content = border;

        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };

        timer.Tick += (_, _) =>
        {
            timer.Stop();
            toast.Close();
        };

        border.MouseLeftButtonDown += (_, _) => toast.Close();
        toast.Closed += (_, _) =>
        {
            timer.Stop();
            open.Remove(toast);
        };

        toast.Loaded += (_, _) =>
        {
            var source = PresentationSource.FromVisual(owner);
            var corner = new Point(owner.ActualWidth, owner.ActualHeight);

            if (source?.CompositionTarget != null)
            {
                var screen = owner.PointToScreen(corner);
                corner = source.CompositionTarget.TransformFromDevice.Transform(screen);
            }
            else
            {
                corner = new Point(owner.Left + owner.ActualWidth, owner.Top + owner.ActualHeight);
            }

            double lift = 0;
            foreach (var other in open)
                lift += other.ActualHeight + 10;

            toast.Left = corner.X - toast.ActualWidth - 24;
            toast.Top = corner.Y - toast.ActualHeight - 24 - lift;
            open.Add(toast);
            timer.Start();
        };

        toast.Show();
    }
}