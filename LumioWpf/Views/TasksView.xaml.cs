
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LumioWpf.Views;

public partial class TasksView : UserControl
{
    private static readonly List<TaskItem> tasks = new();
    private string category = "Active";

    public TasksView()
    {
        InitializeComponent();
        ActiveButton.IsChecked = true;
        RefreshTasks();
    }

    private sealed class TaskItem
    {
        public string Title { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Description { get; set; } = "";
        public DateTime DueDate { get; set; }
        public bool Submitted { get; set; }
        public string Attachment { get; set; } = "";

        public string Status => Submitted
            ? "Submitted"
            : DueDate.Date < DateTime.Today
                ? "Overdue"
                : "Active";
    }

    private void Category_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton button)
        {
            category = button.Tag?.ToString() ?? "Active";
            RefreshTasks();
        }
    }

    private void RefreshTasks()
    {
        if (TaskCards == null || EmptyTasksPanel == null)
            return;

        CategoryTitle.Text = $"{category} tasks";
        EmptyTasksText.Text =
            $"No {category.ToLowerInvariant()} tasks";

        TaskCards.Children.Clear();

        var visible = tasks
            .Where(t => t.Status == category)
            .OrderBy(t => t.DueDate)
            .ToList();

        EmptyTasksPanel.Visibility = visible.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        foreach (var task in visible)
            TaskCards.Children.Add(CreateCard(task));
    }

    private void ApplyTheme(Control control)
    {
        control.SetResourceReference(
            Control.BackgroundProperty, "Brush26060D");
        control.SetResourceReference(
            Control.ForegroundProperty, "BrushFFF5F6");
        control.SetResourceReference(
            Control.BorderBrushProperty, "Brush65303D");
    }

    private TextBlock Text(string value, double size = 14,
        bool muted = false)
    {
        var text = new TextBlock
        {
            Text = value,
            FontSize = size,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };

        text.SetResourceReference(
            TextBlock.ForegroundProperty,
            muted ? "BrushC6A4AD" : "BrushFFF5F6");

        return text;
    }

    private Button ActionButton(string title, bool primary = false)
    {
        var button = new Button
        {
            Content = title,
            MinWidth = 90,
            Height = 36,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = System.Windows.Input.Cursors.Hand
        };

        ApplyTheme(button); button.Style = (Style)FindResource("TaskActionButtonStyle");

        if (primary)
        {
            button.SetResourceReference(
                Control.BackgroundProperty, "Brush900D30");
            button.Foreground = Brushes.White;
        }

        return button;
    }

    private Border CreateCard(TaskItem task)
    {
        var panel = new StackPanel();

        var title = Text(task.Title, 19);
        title.FontWeight = FontWeights.SemiBold;

        panel.Children.Add(title);
        panel.Children.Add(Text(task.Subject, 13, true));
        panel.Children.Add(Text(task.Description));

        var footer = new DockPanel
        {
            Margin = new Thickness(0, 10, 0, 0)
        };

        var view = ActionButton("View task", true);
        view.Click += (_, _) => ShowTask(task);

        DockPanel.SetDock(view, Dock.Right);
        footer.Children.Add(view);

        var date = Text($"Due: {task.DueDate.ToString("dd MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB"))}", 13, true);
        date.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(date);

        panel.Children.Add(footer);

        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18),
            Margin = new Thickness(0, 0, 0, 12),
            Child = panel
        };

        card.SetResourceReference(
            Border.BackgroundProperty, "Brush381019");
        card.SetResourceReference(
            Border.BorderBrushProperty, "Brush65303D");

        return card;
    }

    private Window CreateDialog(string title, out StackPanel panel)
    {
        panel = new StackPanel();

        var heading = Text(title, 25);
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(0, 0, 0, 22);
        panel.Children.Add(heading);

        var border = new Border
        {
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24),
            Child = new ScrollViewer
            {
                Content = panel,
                VerticalScrollBarVisibility =
                    ScrollBarVisibility.Auto
            }
        };

        border.SetResourceReference(
            Border.BackgroundProperty, "Brush26060D");
        border.SetResourceReference(
            Border.BorderBrushProperty, "Brush65303D");

        return new Window
        {
            Title = title,
            Owner = Window.GetWindow(this),
            Width = 480,
            SizeToContent = SizeToContent.Height,
            MaxHeight = SystemParameters.WorkArea.Height - 40,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Content = border
        };
    }

    private TextBox AddField(StackPanel panel,
        string label, string value = "", bool multiline = false)
    {
        panel.Children.Add(Text(label));

        var input = new TextBox
        {
            Text = value,
            Height = multiline ? 100 : 38,
            AcceptsReturn = multiline,
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 16)
        };

        ApplyTheme(input);
        panel.Children.Add(input);

        return input;
    }

    private StackPanel ButtonRow(StackPanel panel)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0)
        };

        panel.Children.Add(row);
        return row;
    }

    private void CreateTask_Click(object sender, RoutedEventArgs e)
    {
        EditTask(null);
    }

    private void EditTask(TaskItem? existing)
    {
        var dialog = CreateDialog(
            existing == null ? "Create task" : "Edit task",
            out var panel);

        var title = AddField(panel, "Task title",
            existing?.Title ?? "");

        var subject = AddField(panel, "Subject",
            existing?.Subject ?? "");

        var description = AddField(panel, "Description",
            existing?.Description ?? "", true);

        panel.Children.Add(Text("Due date"));

        var date = new DatePicker
        {
            SelectedDate = existing?.DueDate
                ?? DateTime.Today.AddDays(1),
            Height = 38
        };

        date.Language = System.Windows.Markup.XmlLanguage.GetLanguage("en-GB"); ApplyTheme(date);
        panel.Children.Add(date);

        var error = Text("");
        error.SetResourceReference(
            TextBlock.ForegroundProperty, "BrushF04B70");
        panel.Children.Add(error);

        var row = ButtonRow(panel);
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;

        var save = ActionButton(
            existing == null ? "Create task" : "Save", true);

        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(title.Text)
                || date.SelectedDate == null)
            {
                error.Text = "Enter a task title and due date.";
                return;
            }

            var task = existing ?? new TaskItem();

            task.Title = title.Text.Trim();
            task.Subject = subject.Text.Trim();
            task.Description = description.Text.Trim();
            task.DueDate = date.SelectedDate.Value;

            if (existing == null)
                tasks.Add(task);

            dialog.Close();
            RefreshTasks();
        };

        row.Children.Add(cancel);
        row.Children.Add(save);

        dialog.ShowDialog();
    }

    private void ShowTask(TaskItem task)
    {
        var dialog = CreateDialog(task.Title, out var panel);

        panel.Children.Add(Text(task.Subject, 15, true));
        panel.Children.Add(Text(task.Description));
        panel.Children.Add(Text(
            $"Due: {task.DueDate.ToString("dd MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB"))}", 14, true));
        panel.Children.Add(Text($"Status: {task.Status}"));

        var attachment = Text(
            string.IsNullOrEmpty(task.Attachment)
                ? "No attachment"
                : System.IO.Path.GetFileName(task.Attachment),
            13, true);

        panel.Children.Add(attachment);

        var attach = ActionButton("Attach file");
        attach.HorizontalAlignment = HorizontalAlignment.Left;
        attach.IsEnabled = !task.Submitted;

        attach.Click += (_, _) =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "All files (*.*)|*.*"
            };

            if (picker.ShowDialog(dialog) == true)
            {
                task.Attachment = picker.FileName;
                attachment.Text =
                    System.IO.Path.GetFileName(picker.FileName);
            }
        };

        panel.Children.Add(attach);

        var row = ButtonRow(panel);

        var edit = ActionButton("Edit");
        edit.Click += (_, _) =>
        {
            dialog.Close();
            EditTask(task);
        };

        var delete = ActionButton("Delete");
        delete.Click += (_, _) =>
        {
            dialog.Close();
            ConfirmDelete(task);
        };

        var close = ActionButton("Close");
        close.IsCancel = true;

        var submit = ActionButton("Submit task", true);
        submit.IsEnabled = !task.Submitted;
        submit.Click += (_, _) =>
        {
            task.Submitted = true;
            dialog.Close();
            RefreshTasks();
        };

        row.Children.Add(edit);
        row.Children.Add(delete);
        row.Children.Add(close);
        row.Children.Add(submit);

        dialog.ShowDialog();
    }

    private void ConfirmDelete(TaskItem task)
    {
        var dialog = CreateDialog("Delete task?", out var panel);
        panel.Children.Add(Text($"Delete {task.Title}?"));

        var row = ButtonRow(panel);

        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;

        var delete = ActionButton("Delete", true);
        delete.Background = new SolidColorBrush(
            Color.FromRgb(181, 22, 64));

        delete.Click += (_, _) =>
        {
            tasks.Remove(task);
            dialog.Close();
            RefreshTasks();
        };

        row.Children.Add(cancel);
        row.Children.Add(delete);

        dialog.ShowDialog();
    }
}
