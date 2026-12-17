using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf.Views;

public partial class TasksView
{
    private readonly List<AssignedTaskGroupDto> _assignedGroups = new();
    private bool _canManageAssigned;
    private bool _realtimeSubscribed;
    private Action? _refreshOpenReviewDialog;

    private void InitializeTaskRealtime()
    {
        Loaded += (_, _) =>
        {
            if (_realtimeSubscribed)
                return;

            UchatClientService.Instance.TasksUpdated += OnTasksUpdatedFromServer;
            _realtimeSubscribed = true;
        };

        Unloaded += (_, _) =>
        {
            if (!_realtimeSubscribed)
                return;

            UchatClientService.Instance.TasksUpdated -= OnTasksUpdatedFromServer;
            _realtimeSubscribed = false;
        };
    }

    private void OnTasksUpdatedFromServer()
    {
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (!IsLoaded)
                return;

            await LoadTasksAsync();
            _refreshOpenReviewDialog?.Invoke();
        });
    }

    private async Task LoadAssignedTasksAsync()
    {
        var res = await UchatClientService.Instance.GetAssignedTasksAsync();
        if (!res.Success)
            return;

        _assignedGroups.Clear();
        if (res.Groups is not null)
            _assignedGroups.AddRange(res.Groups);

        _canManageAssigned = res.CanManageTasks;

        if (AssignedButton is not null)
            AssignedButton.Visibility = _canManageAssigned
                ? Visibility.Visible
                : Visibility.Collapsed;

        if (!_canManageAssigned && category == "Assigned")
        {
            category = "Active";
            if (ActiveButton is not null)
                ActiveButton.IsChecked = true;
        }
    }

    private async Task ReloadAssignedAndRefreshAsync()
    {
        await LoadAssignedTasksAsync();
        if (category == "Assigned")
            RefreshTasks();
    }

    private void RenderAssignedTasks()
    {
        EmptyTasksPanel.Visibility = _assignedGroups.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        foreach (var group in _assignedGroups)
            TaskCards.Children.Add(CreateAssignedCard(group));
    }

    private Border CreateAssignedCard(AssignedTaskGroupDto group)
    {
        var panel = new StackPanel();

        var title = Text(group.Title, 18);
        title.FontWeight = FontWeights.SemiBold;

        var subtitle = !string.IsNullOrWhiteSpace(group.GroupName) &&
                       !string.Equals(group.GroupName, group.Subject, StringComparison.OrdinalIgnoreCase)
            ? $"{group.GroupName}  •  {group.Subject}"
            : group.Subject;

        panel.Children.Add(title);
        panel.Children.Add(Text(subtitle, 13, true));

        if (!string.IsNullOrWhiteSpace(group.Description))
            panel.Children.Add(Text(group.Description));

        if (!string.IsNullOrWhiteSpace(group.MaterialFileName))
        {
            var matLink = Text($"Material: {Path.GetFileName(group.MaterialFileName)}", 12, true);
            matLink.Margin = new Thickness(0, 4, 0, 0);
            matLink.TextDecorations = TextDecorations.Underline;
            matLink.Cursor = System.Windows.Input.Cursors.Hand;
            matLink.MouseLeftButtonUp += async (_, _) =>
            {
                var firstTaskId = group.Submissions.FirstOrDefault()?.TaskId;
                if (firstTaskId is int taskId)
                    await OpenTaskMaterialAsync(taskId, group.MaterialFileName);
            };
            panel.Children.Add(matLink);
        }

        var statsText = $"Submitted: {group.SubmittedCount} / {group.TotalCount}   •   Accepted: {group.AcceptedCount}";
        if (group.ReturnedCount > 0)
            statsText += $"   •   Returned: {group.ReturnedCount}";

        var stats = Text(statsText, 13);
        stats.FontWeight = FontWeights.SemiBold;
        stats.Margin = new Thickness(0, 6, 0, 4);
        panel.Children.Add(stats);

        var footer = new DockPanel
        {
            Margin = new Thickness(0, 10, 0, 0)
        };

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };

        var editBtn = ActionButton("Edit");
        editBtn.Margin = new Thickness(0, 0, 8, 0);
        editBtn.Click += (_, _) => OpenEditAssignedTaskDialog(group);

        var deleteBtn = ActionButton("Delete");
        deleteBtn.Margin = new Thickness(0, 0, 8, 0);
        deleteBtn.Click += (_, _) => ConfirmAndDeleteAssignedTask(group);

        var review = ActionButton("Review", true);
        review.Click += (_, _) => OpenReviewDialog(group.AssignmentKey);

        actions.Children.Add(editBtn);
        actions.Children.Add(deleteBtn);
        actions.Children.Add(review);

        DockPanel.SetDock(actions, Dock.Right);
        var due = Text($"Due {group.DueDate.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-US"))}", 12, true);
        due.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(actions);
        footer.Children.Add(due);
        
        panel.Children.Add(footer);

        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18),
            Margin = new Thickness(0, 0, 0, 14),
            Child = panel
        };

        card.SetResourceReference(Border.BackgroundProperty, "Brush3B101B");
        card.SetResourceReference(Border.BorderBrushProperty, "Brush4E182B");

        return card;
    }

    private void ConfirmAndDeleteAssignedTask(AssignedTaskGroupDto group)
    {
        var dialog = CreateDialog("Delete assigned task", out var panel);

        panel.Children.Add(Text(
            $"Delete \"{group.Title}\" for all {group.TotalCount} assigned member(s)?",
            14));

        var note = Text("All student submissions and attached files for this task will be permanently removed.", 12, true);
        note.Margin = new Thickness(0, 6, 0, 0);
        panel.Children.Add(note);

        var error = Text("", 12);
        error.Foreground = new SolidColorBrush(Color.FromRgb(255, 107, 107));
        error.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(error);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };

        var cancelBtn = ActionButton("Cancel");
        cancelBtn.IsCancel = true;
        cancelBtn.Margin = new Thickness(0, 0, 8, 0);
        cancelBtn.Click += (_, _) => dialog.Close();

        var confirmBtn = ActionButton("Delete", true);
        confirmBtn.Click += async (_, _) =>
        {
            error.Text = "";
            cancelBtn.IsEnabled = false;
            confirmBtn.IsEnabled = false;

            var res = await UchatClientService.Instance.DeleteAssignedTaskAsync(group.AssignmentKey);
            if (!res.Success)
            {
                error.Text = res.Error ?? "Failed to delete assigned task.";
                cancelBtn.IsEnabled = true;
                confirmBtn.IsEnabled = true;
                return;
            }

            dialog.Close();
            await LoadAssignedTasksAsync();
            RefreshTasks();
        };

        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(confirmBtn);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
    }


    private void OpenEditAssignedTaskDialog(AssignedTaskGroupDto group)
    {
        var dialog = CreateDialog("Edit assigned task", out var panel);

        TextBox CreateInput(string initialText, bool multiline = false)
        {
            var tb = new TextBox
            {
                Text = initialText,
                Margin = new Thickness(0, 4, 0, 10),
                Padding = new Thickness(10, 8, 10, 8),
                BorderThickness = new Thickness(1),
                FontSize = 13,
                CaretBrush = Brushes.White
            };

            if (multiline)
            {
                tb.AcceptsReturn = true;
                tb.TextWrapping = TextWrapping.Wrap;
                tb.Height = 84;
                tb.VerticalContentAlignment = VerticalAlignment.Top;
                tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            }

            tb.SetResourceReference(Control.BackgroundProperty, "Brush3B101B");
            tb.SetResourceReference(Control.BorderBrushProperty, "Brush4E182B");
            tb.SetResourceReference(Control.ForegroundProperty, "BrushFFF5F6");
            return tb;
        }

        panel.Children.Add(Text("Title", 12, true));
        var titleBox = CreateInput(group.Title);
        panel.Children.Add(titleBox);

        panel.Children.Add(Text("Subject", 12, true));
        var subjectBox = CreateInput(group.Subject);
        panel.Children.Add(subjectBox);

        panel.Children.Add(Text("Description", 12, true));
        var descriptionBox = CreateInput(group.Description, multiline: true);
        panel.Children.Add(descriptionBox);

        panel.Children.Add(Text("Due date", 12, true));
        var datePicker = new DatePicker
        {
            SelectedDate = group.DueDate.Date,
            Margin = new Thickness(0, 4, 0, 10)
        };
        panel.Children.Add(datePicker);

        string? newMaterialPath = null;
        bool removeMaterial = false;
        string existingMaterialName = group.MaterialFileName ?? string.Empty;

        panel.Children.Add(Text("Task material (optional)", 12, true));

        var materialRow = new DockPanel
        {
            Margin = new Thickness(0, 4, 0, 10)
        };

        var matButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };

        var pickMatBtn = ActionButton(string.IsNullOrWhiteSpace(existingMaterialName) ? "Attach file" : "Replace");
        var openMatBtn = ActionButton("Open");
        openMatBtn.Margin = new Thickness(6, 0, 0, 0);
        var removeMatBtn = ActionButton("Remove");
        removeMatBtn.Margin = new Thickness(6, 0, 0, 0);

        matButtons.Children.Add(pickMatBtn);
        matButtons.Children.Add(openMatBtn);
        matButtons.Children.Add(removeMatBtn);
        DockPanel.SetDock(matButtons, Dock.Right);

        var matNameText = Text("", 12, true);
        matNameText.VerticalAlignment = VerticalAlignment.Center;
        matNameText.TextTrimming = TextTrimming.CharacterEllipsis;
        matNameText.Margin = new Thickness(0, 0, 8, 0);

        materialRow.Children.Add(matButtons);
        materialRow.Children.Add(matNameText);
        panel.Children.Add(materialRow);

        void RefreshMaterialUi()
        {
            if (!string.IsNullOrWhiteSpace(newMaterialPath))
            {
                matNameText.Text = Path.GetFileName(newMaterialPath);
                pickMatBtn.Content = "Replace";
                openMatBtn.Visibility = Visibility.Collapsed;
                removeMatBtn.Visibility = Visibility.Visible;
            }
            else if (!removeMaterial && !string.IsNullOrWhiteSpace(existingMaterialName))
            {
                matNameText.Text = Path.GetFileName(existingMaterialName);
                pickMatBtn.Content = "Replace";
                openMatBtn.Visibility = group.Submissions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                removeMatBtn.Visibility = Visibility.Visible;
            }
            else
            {
                matNameText.Text = "No file attached";
                pickMatBtn.Content = "Attach file";
                openMatBtn.Visibility = Visibility.Collapsed;
                removeMatBtn.Visibility = Visibility.Collapsed;
            }
        }

     RefreshMaterialUi();

        var note = Text($"Changes will apply to all {group.TotalCount} assigned member(s). Existing submissions stay intact.", 11, true);
        note.Margin = new Thickness(0, 2, 0, 0);
        panel.Children.Add(note);

        var error = Text("", 12);
        error.Foreground = new SolidColorBrush(Color.FromRgb(255, 107, 107));
        error.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(error);

        pickMatBtn.Click += (_, _) =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "All files (*.*)|*.*"
            };

            if (picker.ShowDialog() != true)
                return;

            var fi = new FileInfo(picker.FileName);
            if (fi.Length == 0)
            {
                error.Text = "Selected file is empty.";
                return;
            }
            if (fi.Length > 10 * 1024 * 1024)
            {
                error.Text = "File size cannot exceed 10 MB.";
                return;
            }

            error.Text = "";
            newMaterialPath = picker.FileName;
            removeMaterial = false;
            RefreshMaterialUi();
        };

        openMatBtn.Click += async (_, _) =>
        {
            var firstTaskId = group.Submissions.FirstOrDefault()?.TaskId;
            if (firstTaskId is int taskId)
                await OpenTaskMaterialAsync(taskId, existingMaterialName, error);
        };

        removeMatBtn.Click += (_, _) =>
        {
            newMaterialPath = null;
            removeMaterial = !string.IsNullOrWhiteSpace(existingMaterialName);
            RefreshMaterialUi();
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };

        var cancelBtn = ActionButton("Cancel");
        cancelBtn.IsCancel = true;
        cancelBtn.Margin = new Thickness(0, 0, 8, 0);
        cancelBtn.Click += (_, _) => dialog.Close();

        var saveBtn = ActionButton("Save", true);
        saveBtn.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(titleBox.Text) || datePicker.SelectedDate == null)
            {
                error.Text = "Enter a task title and due date.";
                return;
            }

            error.Text = "";
            cancelBtn.IsEnabled = false;
            saveBtn.IsEnabled = false;

            var dueDate = DateTime.SpecifyKind(datePicker.SelectedDate.Value.Date, DateTimeKind.Unspecified);

            string? matFileName = null;
            string? matBase64 = null;

            if (!string.IsNullOrWhiteSpace(newMaterialPath))
            {
                var bytes = await File.ReadAllBytesAsync(newMaterialPath);
                matFileName = Path.GetFileName(newMaterialPath);
                matBase64 = Convert.ToBase64String(bytes);
            }

            var res = await UchatClientService.Instance.UpdateAssignedTaskAsync(
                group.AssignmentKey,
                titleBox.Text.Trim(),
                subjectBox.Text.Trim(),
                descriptionBox.Text.Trim(),
                dueDate,
                matFileName,
                matBase64,
                removeMaterial);

            if (!res.Success)
            {
                error.Text = res.Error ?? "Failed to update assigned task.";
                cancelBtn.IsEnabled = true;
                saveBtn.IsEnabled = true;
                return;
            }

            dialog.Close();
            await LoadAssignedTasksAsync();
            RefreshTasks();
        };

        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(saveBtn);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
    }

    private async Task OpenTaskMaterialAsync(int taskId, string fallbackFileName, TextBlock? errorTarget = null)
    {
        if (errorTarget != null)
            errorTarget.Text = "";

        try
        {
            var res = await UchatClientService.Instance.DownloadTaskFileAsync(taskId, isMaterial: true);
            if (!res.Success || string.IsNullOrWhiteSpace(res.Base64Data))
            {
                if (errorTarget != null)
                    errorTarget.Text = res.Error ?? "Failed to download material.";
                return;
            }

            var safeName = Path.GetFileName(res.FileName ?? fallbackFileName);
            var tempDir = Path.Combine(Path.GetTempPath(), "Lumio", "tasks");
            Directory.CreateDirectory(tempDir);

            var localPath = Path.Combine(tempDir, $"material_{taskId}_{safeName}");
            await File.WriteAllBytesAsync(localPath, Convert.FromBase64String(res.Base64Data));

            Process.Start(new ProcessStartInfo
            {
                FileName = localPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            if (errorTarget != null)
                errorTarget.Text = $"Cannot open material: {ex.Message}";
        }
    }

    private TextBlock CreateReviewBadge(bool submitted, string reviewStatus)
    {
        if (string.Equals(reviewStatus, "Accepted", StringComparison.OrdinalIgnoreCase))
        {
            var tb = Text("Accepted", 12);
            tb.FontWeight = FontWeights.SemiBold;
            tb.Foreground = new SolidColorBrush(Color.FromRgb(52, 179, 123));
            return tb;
        }

        if (string.Equals(reviewStatus, "Returned", StringComparison.OrdinalIgnoreCase))
        {
            var tb = Text("Returned", 12);
            tb.FontWeight = FontWeights.SemiBold;
            tb.Foreground = new SolidColorBrush(Color.FromRgb(232, 93, 111));
            return tb;
        }

        if (submitted || string.Equals(reviewStatus, "Pending", StringComparison.OrdinalIgnoreCase))
        {
            var tb = Text("Pending review", 12);
            tb.FontWeight = FontWeights.SemiBold;
            tb.Foreground = new SolidColorBrush(Color.FromRgb(229, 160, 53));
            return tb;
        }

        return Text("Not submitted", 12, true);
    }

    private void OpenReviewDialog(string assignmentKey)
    {
        var initialGroup = _assignedGroups.FirstOrDefault(g => g.AssignmentKey == assignmentKey);
        if (initialGroup is null)
            return;

        var dialog = CreateDialog(initialGroup.Title, out var panel);
        dialog.Width = 560;

        var meta = !string.IsNullOrWhiteSpace(initialGroup.GroupName) &&
                   !string.Equals(initialGroup.GroupName, initialGroup.Subject, StringComparison.OrdinalIgnoreCase)
            ? $"{initialGroup.GroupName}  •  {initialGroup.Subject}"
            : initialGroup.Subject;

        panel.Children.Add(Text(meta, 14, true));

        if (!string.IsNullOrWhiteSpace(initialGroup.Description))
            panel.Children.Add(Text(initialGroup.Description));

        panel.Children.Add(Text(
            $"Due: {initialGroup.DueDate.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}",
            13,
            true));

        var summaryText = Text("", 13);
        summaryText.FontWeight = FontWeights.SemiBold;
        summaryText.Margin = new Thickness(0, 6, 0, 8);
        panel.Children.Add(summaryText);

        var error = Text("");
        error.Foreground = new SolidColorBrush(Color.FromRgb(255, 107, 107));
        error.FontWeight = FontWeights.SemiBold;
        panel.Children.Add(error);

        var submissionsPanel = new StackPanel
        {
            Margin = new Thickness(0, 4, 4, 8)
        };

        var submissionsScroll = new ScrollViewer
        {
            Content = submissionsPanel,
            MaxHeight = 380,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        panel.Children.Add(submissionsScroll);

        void RebuildSubmissions()
        {
            var group = _assignedGroups.FirstOrDefault(g => g.AssignmentKey == assignmentKey);
            if (group is null)
            {
                dialog.Close();
                return;
            }

            var summary = $"Submitted: {group.SubmittedCount} / {group.TotalCount}   •   Accepted: {group.AcceptedCount}";
            if (group.ReturnedCount > 0)
                summary += $"   •   Returned: {group.ReturnedCount}";
            summaryText.Text = summary;

            submissionsPanel.Children.Clear();

            if (group.Submissions.Count == 0)
            {
                submissionsPanel.Children.Add(Text("No students assigned.", 13, true));
                return;
            }

            foreach (var sub in group.Submissions)
            {
                var itemPanel = new StackPanel();

                var header = new DockPanel();
                var badge = CreateReviewBadge(sub.Submitted, sub.ReviewStatus);
                badge.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(badge, Dock.Right);
                header.Children.Add(badge);

                var studentName = Text(sub.StudentName, 15);
                studentName.FontWeight = FontWeights.SemiBold;
                header.Children.Add(studentName);
                itemPanel.Children.Add(header);

                if (sub.SubmittedAtUtc is DateTime submittedAt)
                {
                    itemPanel.Children.Add(Text(
                        $"Submitted: {submittedAt.ToLocalTime().ToString("dd MMM yyyy, HH:mm", CultureInfo.GetCultureInfo("en-GB"))}",
                        12,
                        true));
                }

                if (!string.IsNullOrWhiteSpace(sub.Attachment))
                {
                    var fileRow = new DockPanel
                    {
                        Margin = new Thickness(0, 6, 0, 4)
                    };

                    var openBtn = ActionButton("Open file");
                    openBtn.Height = 30;
                    openBtn.Margin = new Thickness(8, 0, 0, 0);
                    openBtn.Click += async (_, _) =>
                    {
                        openBtn.IsEnabled = false;
                        await OpenSubmissionFileAsync(sub.TaskId, sub.Attachment, error);
                        openBtn.IsEnabled = true;
                    };

                    DockPanel.SetDock(openBtn, Dock.Right);
                    fileRow.Children.Add(openBtn);

                    var fileName = Text(Path.GetFileName(sub.Attachment), 13, true);
                    fileName.VerticalAlignment = VerticalAlignment.Center;
                    fileRow.Children.Add(fileName);

                    itemPanel.Children.Add(fileRow);
                }
                else if (sub.Submitted)
                {
                    itemPanel.Children.Add(Text("No file attached", 12, true));
                }

                if (!string.IsNullOrWhiteSpace(sub.ReviewComment))
                    itemPanel.Children.Add(Text($"Last comment: {sub.ReviewComment}", 12, true));

                if (sub.Submitted)
                {
                    itemPanel.Children.Add(Text("Comment (optional)", 12, true));

                    var commentBox = new TextBox
                    {
                        Text = sub.ReviewComment ?? "",
                        Height = 34,
                        Padding = new Thickness(10, 0, 10, 0),
                        VerticalContentAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 0, 8)
                    };
                    ApplyTheme(commentBox);
                    itemPanel.Children.Add(commentBox);

                    var actions = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right
                    };

                    var returnBtn = ActionButton("Return");
                    returnBtn.Height = 32;

                    var acceptBtn = ActionButton("Accept", true);
                    acceptBtn.Height = 32;
                    acceptBtn.IsEnabled = !string.Equals(sub.ReviewStatus, "Accepted", StringComparison.OrdinalIgnoreCase);

                    async Task SubmitReviewAsync(bool accept)
                    {
                        error.Text = "";
                        returnBtn.IsEnabled = false;
                        acceptBtn.IsEnabled = false;

                        var res = await UchatClientService.Instance.ReviewTaskAsync(
                            sub.TaskId,
                            accept,
                            commentBox.Text);

                        if (!res.Success)
                        {
                            error.Text = res.Error ?? "Failed to save review.";
                            returnBtn.IsEnabled = true;
                            acceptBtn.IsEnabled = !string.Equals(sub.ReviewStatus, "Accepted", StringComparison.OrdinalIgnoreCase);
                            return;
                        }

                        await LoadAssignedTasksAsync();
                        RefreshTasks();
                        RebuildSubmissions();
                    }

                    returnBtn.Click += async (_, _) => await SubmitReviewAsync(false);
                    acceptBtn.Click += async (_, _) => await SubmitReviewAsync(true);

                    actions.Children.Add(returnBtn);
                    actions.Children.Add(acceptBtn);
                    itemPanel.Children.Add(actions);
                }

                var subCard = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(14),
                    Margin = new Thickness(0, 0, 0, 10),
                    Child = itemPanel
                };

                subCard.SetResourceReference(Border.BackgroundProperty, "Brush3B101B");
                subCard.SetResourceReference(Border.BorderBrushProperty, "Brush4E182B");

                submissionsPanel.Children.Add(subCard);
            }
        }

        RebuildSubmissions();

        var footerRow = ButtonRow(panel);
        var close = ActionButton("Close");
        close.IsCancel = true;
        footerRow.Children.Add(close);

        Action rebuildAction = RebuildSubmissions;
        _refreshOpenReviewDialog = rebuildAction;
        dialog.Closed += (_, _) =>
        {
            if (ReferenceEquals(_refreshOpenReviewDialog, rebuildAction))
                _refreshOpenReviewDialog = null;
        };

        dialog.ShowDialog();
    }

    private static async Task OpenSubmissionFileAsync(int taskId, string attachmentName, TextBlock error)
    {
        error.Text = "";
        try
        {
            var res = await UchatClientService.Instance.DownloadTaskFileAsync(taskId);
            if (!res.Success || string.IsNullOrWhiteSpace(res.Base64Data))
            {
                error.Text = res.Error ?? "Failed to download file.";
                return;
            }

            var safeName = Path.GetFileName(res.FileName ?? attachmentName);
            var tempDir = Path.Combine(Path.GetTempPath(), "Lumio", "tasks");
            Directory.CreateDirectory(tempDir);

            var localPath = Path.Combine(tempDir, $"{taskId}_{safeName}");
            await File.WriteAllBytesAsync(localPath, Convert.FromBase64String(res.Base64Data));

            Process.Start(new ProcessStartInfo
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
}
