using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LumioWpf.Views;

public static class LumioToast
{
    private const int MaxVisibleToasts = 3;

    private sealed class ToastEntry(
        Window window,
        string baseTitle,
        TextBlock heading,
        TextBlock description,
        DispatcherTimer timer)
    {
        public Window Window { get; } = window;
        public string BaseTitle { get; } = baseTitle;
        public TextBlock Heading { get; } = heading;
        public TextBlock Description { get; } = description;
        public DispatcherTimer Timer { get; } = timer;
        public int Count { get; set; } = 1;
    }

    private static readonly List<ToastEntry> open = new();
    private static Window? trackedOwner;

    public static void Show(Window? owner, string title, string message)
    {
        if (owner != null)
            AttachOwner(owner);

        var existing = open.FirstOrDefault(t =>
            string.Equals(t.BaseTitle, title, StringComparison.OrdinalIgnoreCase));

        if (existing != null)
        {
            existing.Count++;
            existing.Heading.Text = $"{existing.BaseTitle} ({existing.Count})";
            existing.Description.Text = message;

            existing.Timer.Stop();
            existing.Timer.Start();
            RepositionAll();
            return;
        }

        while (open.Count >= MaxVisibleToasts)
        {
            var oldest = open[0];
            open.RemoveAt(0);
            oldest.Timer.Stop();
            oldest.Window.Close();
        }

        var toast = new Window
        {
            Owner = null,
            Topmost = true,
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
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = new SymbolIcon
        {
            Symbol = SymbolRegular.Alert24,
            FontSize = 25,
            VerticalAlignment = VerticalAlignment.Top
        };
        icon.SetResourceReference(Control.ForegroundProperty, "BrushF04B70");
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
        heading.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

        var description = new TextBlock
        {
            Text = message,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        };
        description.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

        panel.Children.Add(heading);
        panel.Children.Add(description);
        grid.Children.Add(panel);

        var border = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18),
            BorderThickness = new Thickness(1),
            Child = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        border.SetResourceReference(Border.BackgroundProperty, "Brush381019");
        border.SetResourceReference(Border.BorderBrushProperty, "BrushA53C57");

        toast.Content = border;

        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };

        var entry = new ToastEntry(toast, title, heading, description, timer);
        open.Add(entry);

        timer.Tick += (_, _) =>
        {
            timer.Stop();
            toast.Close();
        };

        border.MouseLeftButtonDown += (_, _) => toast.Close();
        toast.SizeChanged += (_, _) => RepositionAll();

        toast.Closed += (_, _) =>
        {
            timer.Stop();
            open.Remove(entry);
            RepositionAll();
        };

        toast.Loaded += (_, _) =>
        {
            RepositionAll();
            timer.Start();
        };

        border.Measure(new Size(420, double.PositiveInfinity));
        var area = SystemParameters.WorkArea;

        toast.Left = area.Right -
            Math.Clamp(border.DesiredSize.Width, 240, 420) - 16;

        toast.Top = area.Bottom -
            border.DesiredSize.Height - 16;

        toast.Show();
    }

    private static void AttachOwner(Window owner)
    {
        if (ReferenceEquals(trackedOwner, owner))
            return;

        if (trackedOwner != null)
        {
            trackedOwner.LocationChanged -= OnOwnerMoved;
            trackedOwner.SizeChanged -= OnOwnerMoved;
            trackedOwner.StateChanged -= OnOwnerMoved;
        }

        trackedOwner = owner;
        trackedOwner.LocationChanged += OnOwnerMoved;
        trackedOwner.SizeChanged += OnOwnerMoved;
        trackedOwner.StateChanged += OnOwnerMoved;
    }

    private static void OnOwnerMoved(object? sender, EventArgs e) => RepositionAll();

    private static void RepositionAll()
    {
        if (open.Count == 0)
            return;

        var workArea = SystemParameters.WorkArea;
        bool ownerVisible = trackedOwner is { IsLoaded: true, IsVisible: true, WindowState: not WindowState.Minimized };

        double ownerRight = workArea.Right;
        double ownerBottom = workArea.Bottom;

        if (ownerVisible && trackedOwner!.WindowState != WindowState.Maximized)
        {
            var source = PresentationSource.FromVisual(trackedOwner);
            var corner = new Point(trackedOwner.ActualWidth, trackedOwner.ActualHeight);

            if (source?.CompositionTarget != null)
            {
                var screen = trackedOwner.PointToScreen(corner);
                corner = source.CompositionTarget.TransformFromDevice.Transform(screen);
            }
            else
            {
                corner = new Point(trackedOwner.Left + trackedOwner.ActualWidth, trackedOwner.Top + trackedOwner.ActualHeight);
            }

            ownerRight = corner.X;
            ownerBottom = corner.Y;
        }

        const double margin = 16;
        double lift = 0;

        foreach (var entry in open)
        {
            var toast = entry.Window;
            if (!toast.IsLoaded || toast.ActualWidth <= 0 || toast.ActualHeight <= 0)
                continue;

            bool isOwned = ownerVisible;
            if (isOwned && !ownerVisible)
            {
                toast.Hide();
                continue;
            }

            if (!toast.IsVisible)
                toast.Show();

            double rightEdge = isOwned ? ownerRight : workArea.Right;
            double bottomEdge = isOwned ? ownerBottom : workArea.Bottom;

            toast.Left = rightEdge - toast.ActualWidth - margin;
            toast.Top = Math.Max(workArea.Top + margin, bottomEdge - toast.ActualHeight - margin - lift);
            lift += toast.ActualHeight + 10;
        }
    }
}
