using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf.Views;

public partial class TasksView : UserControl
{
    private readonly List<TaskItem> tasks = new();
    private string category = "Active";
    private bool _isLoading;

    public TasksView()
    {
        InitializeComponent();
        InitializeTaskRealtime();
        ActiveButton.IsChecked = true;


        Loaded += async (_, _) => await LoadTasksAsync();
        RefreshTasks();
    }

    private sealed class TaskItem
    {
        public int Id { get; set; }
        public string Title { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Description { get; set; } = "";
        public DateTime DueDate { get; set; }
        public bool Submitted { get; set; }
        public string Attachment { get; set; } = "";
        public bool IsAssigned { get; set; }
        public string ReviewStatus { get; set; } = "";
        public string? ReviewComment { get; set; }
        public string MaterialFileName { get; set; } = "";

        public string Status => Submitted
            ? "Submitted"
            : (DueDate.Date < DateTime.Today
                ? "Overdue"
                : "Active");

        public static TaskItem FromDto(TaskItemDto dto) => new()
        {
            Id = dto.Id,
            Title = dto.Title,
            Subject = dto.Subject,
            Description = dto.Description,
            DueDate = DateTime.SpecifyKind(dto.DueDate.Date, DateTimeKind.Unspecified),
            Submitted = dto.Submitted,
            Attachment = dto.Attachment,
            IsAssigned = dto.IsAssigned,
            ReviewStatus = dto.ReviewStatus,
            ReviewComment = dto.ReviewComment,
            MaterialFileName = dto.MaterialFileName
        };
    }

    private async Task LoadTasksAsync()
    {
        if (_isLoading)
            return;

        _isLoading = true;
        try
        {
            var res = await UchatClientService.Instance.GetTasksAsync();
            if (!res.Success)
                return;

            tasks.Clear();
            foreach (var dto in res.Tasks)
                tasks.Add(TaskItem.FromDto(dto));

            await LoadAssignedTasksAsync();

            RefreshTasks();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void Category_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton button)
        {
            category = button.Tag?.ToString() ?? "Active";
            RefreshTasks();

            if (IsLoaded)
            {
                if (category == "Assigned")
                    _ = ReloadAssignedAndRefreshAsync();
                else
                    _ = LoadTasksAsync();
            }
        }
    }

    private void RefreshTasks()
    {
        if (TaskCards == null || EmptyTasksPanel == null)
            return;

        CategoryTitle.Text = $"{category} tasks";
        EmptyTasksText.Text = $"No {category.ToLowerInvariant()} tasks";

        CreateTaskButton.Visibility = category == "Active"
        ? Visibility.Visible
        : Visibility.Collapsed;

        EmptyTasksSubText.Text = category == "Assigned"
        ? "Create a task from a group chat to assign it to members"
        : "Your assignments will appear here";

        TaskCards.Children.Clear();

        if (category == "Assigned")
        {
            RenderAssignedTasks();
            return;
        }

        var visible = tasks
            .Where(t => t.Status == category)
            .OrderBy(t => t.DueDate)
            .ThenBy(t => t.Id)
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

    private TextBlock Text(string value, double size = 14, bool muted = false)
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
            MinWidth = 100,
            Height = 36,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(8, 0, 0, 0),
            Cursor = System.Windows.Input.Cursors.Hand
        };

        ApplyTheme(button);
        button.Style = (Style)FindResource("TaskActionButtonStyle");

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

        if (!string.IsNullOrWhiteSpace(task.ReviewStatus))
       panel.Children.Add(CreateReviewBadge(task.Submitted, task.ReviewStatus));

        var footer = new DockPanel
        {
            Margin = new Thickness(0, 10, 0, 0)
        };

        var view = ActionButton("View task", true);
        view.Click += (_, _) => ShowTask(task);

        DockPanel.SetDock(view, Dock.Right);
        footer.Children.Add(view);

        var date = Text($"Due: {task.DueDate.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}", 13, true);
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
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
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

    private TextBox AddField(StackPanel panel, string label, string value = "", bool multiline = false)
    {
        panel.Children.Add(Text(label, 13, true));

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

        var title = AddField(panel, "Task title", existing?.Title ?? "");
        var subject = AddField(panel, "Subject", existing?.Subject ?? "");
        var description = AddField(panel, "Description", existing?.Description ?? "", true);

        panel.Children.Add(Text("Due date", 13, true));

        var date = new DatePicker
        {
            SelectedDate = existing?.DueDate ?? DateTime.Today.AddDays(1),
            Height = 38
        };

        date.Language = System.Windows.Markup.XmlLanguage.GetLanguage("en-GB");
        ApplyTheme(date);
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

        save.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(title.Text) || date.SelectedDate == null)
            {
                error.Text = "Enter a task title and due date.";
                return;
            }

            save.IsEnabled = false;
            error.Text = "";

            var dueDate = DateTime.SpecifyKind(date.SelectedDate.Value.Date, DateTimeKind.Unspecified);

            if (existing == null)
            {
                var res = await UchatClientService.Instance.CreateTaskAsync(
                    title.Text.Trim(),
                    subject.Text.Trim(),
                    description.Text.Trim(),
                    dueDate);

                if (!res.Success || res.Task is null)
                {
                    error.Text = res.Error ?? "Failed to create task.";
                    save.IsEnabled = true;
                    return;
                }

                tasks.Add(TaskItem.FromDto(res.Task));
            }
            else
            {
                var res = await UchatClientService.Instance.UpdateTaskAsync(
                    existing.Id,
                    title.Text.Trim(),
                    subject.Text.Trim(),
                    description.Text.Trim(),
                    dueDate,
                    existing.Attachment);

                if (!res.Success || res.Task is null)
                {
                    error.Text = res.Error ?? "Failed to update task.";
                    save.IsEnabled = true;
                    return;
                }

                existing.Title = res.Task.Title;
                existing.Subject = res.Task.Subject;
                existing.Description = res.Task.Description;
                existing.DueDate = DateTime.SpecifyKind(res.Task.DueDate.Date, DateTimeKind.Unspecified);
                existing.Submitted = res.Task.Submitted;
                existing.Attachment = res.Task.Attachment;
            }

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
        panel.Children.Add(Text($"Due: {task.DueDate.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}", 14, true));
        panel.Children.Add(Text($"Status: {task.Status}", 14, true));
        if (task.IsAssigned)
            panel.Children.Add(Text("Assigned task (read-only)", 13, true));

        if (!string.IsNullOrWhiteSpace(task.ReviewStatus))
       panel.Children.Add(CreateReviewBadge(task.Submitted, task.ReviewStatus));

        if (!string.IsNullOrWhiteSpace(task.ReviewComment))
            panel.Children.Add(Text($"Comment: {task.ReviewComment}", 13, true));

        var error = Text("");
        error.Foreground = new SolidColorBrush(Color.FromRgb(255, 107, 107));
        error.FontWeight = FontWeights.SemiBold;

        if (!string.IsNullOrWhiteSpace(task.MaterialFileName))
        {
            var matHeader = Text("Task material", 12, true);
            matHeader.Margin = new Thickness(0, 8, 0, 2);
            panel.Children.Add(matHeader);

            var matRow = new DockPanel
            {
                Margin = new Thickness(0, 0, 0, 8)
            };

            var openMatBtn = ActionButton("Open material");
            openMatBtn.Click += async (_, _) => await OpenTaskMaterialAsync(task.Id, task.MaterialFileName, error);
            DockPanel.SetDock(openMatBtn, Dock.Right);

            var matName = Text(Path.GetFileName(task.MaterialFileName), 13);
            matName.TextDecorations = TextDecorations.Underline;
            matName.Cursor = System.Windows.Input.Cursors.Hand;
            matName.VerticalAlignment = VerticalAlignment.Center;
            matName.Margin = new Thickness(0, 0, 10, 0);
            matName.MouseLeftButtonUp += async (_, _) => await OpenTaskMaterialAsync(task.Id, task.MaterialFileName, error);

            matRow.Children.Add(openMatBtn);
            matRow.Children.Add(matName);
            panel.Children.Add(matRow);
        }

        if (task.IsAssigned)
        {
            var subHeader = Text("Your submission", 12, true);
            subHeader.Margin = new Thickness(0, 4, 0, 2);
            panel.Children.Add(subHeader);
        }

       var attachment = Text(
            string.IsNullOrEmpty(task.Attachment)
                ? "No file attached"
                : Path.GetFileName(task.Attachment),
            13,
            true);

        async void OpenAttachment()
        {
            if (string.IsNullOrWhiteSpace(task.Attachment))
            {
                error.Text = "No file attached.";
                return;
            }

            error.Text = "";

            try
            {
                var res = await UchatClientService.Instance.DownloadTaskFileAsync(task.Id);
                if (!res.Success || string.IsNullOrWhiteSpace(res.Base64Data))
                {
                    error.Text = res.Error ?? "Failed to download file.";
                    return;
                }

                var safeName = Path.GetFileName(res.FileName ?? task.Attachment);
                var tempDir = Path.Combine(Path.GetTempPath(), "Lumio", "tasks");
                Directory.CreateDirectory(tempDir);

                var localPath = Path.Combine(tempDir, $"{task.Id}_{safeName}");
                await File.WriteAllBytesAsync(localPath, Convert.FromBase64String(res.Base64Data));

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = localPath,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                error.Text = $"Cannot open file: {ex.Message}";
            }
        }

        void UpdateAttachmentUi()
        {
            var hasFile = !string.IsNullOrWhiteSpace(task.Attachment);
            attachment.Text = hasFile ? Path.GetFileName(task.Attachment) : "No file attached";
            attachment.TextDecorations = hasFile ? TextDecorations.Underline : null;
            attachment.Cursor = hasFile
                ? System.Windows.Input.Cursors.Hand
                : System.Windows.Input.Cursors.Arrow;
        }

        attachment.MouseLeftButtonUp += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(task.Attachment))
                OpenAttachment();
        };

        UpdateAttachmentUi();
        panel.Children.Add(attachment);

        var attach = ActionButton("Attach file");
        attach.Margin = new Thickness(0);
        attach.IsEnabled = !task.Submitted;

        var openFile = ActionButton("Open file");
        openFile.IsEnabled = !string.IsNullOrWhiteSpace(task.Attachment);
        openFile.Click += (_, _) => OpenAttachment();

        var removeFile = ActionButton("Remove file");
        removeFile.IsEnabled = !task.Submitted && !string.IsNullOrWhiteSpace(task.Attachment);
        removeFile.Click += async (_, _) =>
        {
            removeFile.IsEnabled = false;
            attach.IsEnabled = false;
            error.Text = "";

            var res = await UchatClientService.Instance.UpdateTaskAsync(
                task.Id,
                task.Title,
                task.Subject,
                task.Description,
                task.DueDate,
                "");

            if (!res.Success || res.Task is null)
            {
                error.Text = res.Error ?? "Failed to remove attachment.";
                removeFile.IsEnabled = !task.Submitted && !string.IsNullOrWhiteSpace(task.Attachment);
                attach.IsEnabled = !task.Submitted;
                return;
            }

            task.Attachment = res.Task.Attachment;
            UpdateAttachmentUi();
            openFile.IsEnabled = false;
            removeFile.IsEnabled = false;
            attach.IsEnabled = !task.Submitted;
        };

        attach.Click += async (_, _) =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "All files (*.*)|*.*"
            };

            if (picker.ShowDialog() == true)
            {
                var fileInfo = new FileInfo(picker.FileName);
                if (fileInfo.Length == 0)
                {
                    error.Text = "File is empty.";
                    return;
                }

                if (fileInfo.Length > 10 * 1024 * 1024)
                {
                    error.Text = "File size cannot exceed 10 MB.";
                    return;
                }

                attach.IsEnabled = false;
                removeFile.IsEnabled = false;
                error.Text = "";

                try
                {
                    var bytes = await File.ReadAllBytesAsync(picker.FileName);
                    var base64 = Convert.ToBase64String(bytes);

                    var res = await UchatClientService.Instance.UploadTaskFileAsync(
                        task.Id,
                        fileInfo.Name,
                        base64);

                    if (!res.Success || res.Task is null)
                    {
                        error.Text = res.Error ?? "Failed to upload attachment.";
                        attach.IsEnabled = !task.Submitted;
                        removeFile.IsEnabled = !task.Submitted && !string.IsNullOrWhiteSpace(task.Attachment);
                        return;
                    }

                    task.Attachment = res.Task.Attachment;
                    UpdateAttachmentUi();
                    openFile.IsEnabled = true;
                    removeFile.IsEnabled = !task.Submitted;
                    attach.IsEnabled = !task.Submitted;
                    RefreshTasks();
                }
                catch (Exception ex)
                {
                    error.Text = $"Failed to upload file: {ex.Message}";
                    attach.IsEnabled = !task.Submitted;
                    removeFile.IsEnabled = !task.Submitted && !string.IsNullOrWhiteSpace(task.Attachment);
                }
            }
        };

        var fileButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 4, 0, 8)
        };
        fileButtons.Children.Add(attach);
        fileButtons.Children.Add(openFile);
        fileButtons.Children.Add(removeFile); 
        panel.Children.Add(fileButtons);
        panel.Children.Add(error);

        var row = ButtonRow(panel);

        var edit = ActionButton("Edit");
        edit.IsEnabled = !task.Submitted;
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
        submit.Click += async (_, _) =>
        {
            submit.IsEnabled = false;
            error.Text = "";

            var res = await UchatClientService.Instance.SubmitTaskAsync(task.Id, task.Attachment);
            if (!res.Success || res.Task is null)
            {
                error.Text = res.Error ?? "Failed to submit task.";
                submit.IsEnabled = !task.Submitted;
                return;
            }

            task.Submitted = res.Task.Submitted;
            task.Attachment = res.Task.Attachment;
            task.ReviewStatus = res.Task.ReviewStatus;
            task.ReviewComment = res.Task.ReviewComment;
            dialog.Close();
            RefreshTasks();
        };

        if (!task.IsAssigned)
        {
            row.Children.Add(edit);
            row.Children.Add(delete);
        }
        row.Children.Add(close);
        row.Children.Add(submit);

        dialog.ShowDialog();
    }

    private void ConfirmDelete(TaskItem task)
    {
        var dialog = CreateDialog("Delete task", out var panel);
        panel.Children.Add(Text($"Delete \"{task.Title}\"?"));

        var error = Text("");
        error.Foreground = new SolidColorBrush(Color.FromRgb(255, 107, 107));
        error.FontWeight = FontWeights.SemiBold;
        panel.Children.Add(error);

        var row = ButtonRow(panel);

        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;

        var delete = ActionButton("Delete", true);
        delete.Background = new SolidColorBrush(Color.FromRgb(161, 22, 64));

        delete.Click += async (_, _) =>
        {
            delete.IsEnabled = false;
            error.Text = "";

            var res = await UchatClientService.Instance.DeleteTaskAsync(task.Id);
            if (!res.Success)
            {
                error.Text = res.Error ?? "Failed to delete task.";
                delete.IsEnabled = true;
                return;
            }

            tasks.Remove(task);
            dialog.Close();
            RefreshTasks();
        };

        row.Children.Add(cancel);
        row.Children.Add(delete);

        dialog.ShowDialog();
    }
}
