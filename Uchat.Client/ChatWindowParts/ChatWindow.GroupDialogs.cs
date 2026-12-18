using System.Threading.Tasks;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LumioWpf.Services;
using Uchat.Shared.Contracts;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace LumioWpf;

public partial class ChatWindow
{
    private bool ConfirmRemoveMemberDialog(string username, string groupName)
    {
        var dialog = CreateChatDialog(
            "Remove member?",
            $"Are you sure you want to remove {username} from {groupName}?",
            out var panel);

        dialog.Width = 380;
        dialog.MinWidth = 0;
        dialog.MinHeight = 0;
        dialog.Height = double.NaN;
        dialog.SizeToContent = SizeToContent.Height;

        if (dialog.Content is FrameworkElement root)
        {
            root.Width = double.NaN;
            root.Height = double.NaN;
            root.MinWidth = 0;
            root.MinHeight = 0;
        }

        var warning = new TextBlock
        {
            Text = "They will lose access to this group chat immediately.",
            Foreground = DialogBrush("BrushF54976", "#F54976"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 20)
        };

        panel.Children.Add(warning);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        bool confirmed = false;

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var remove = CreateDialogButton("Remove", danger: true);
        remove.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(remove);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
        return confirmed;
    }

    private bool ConfirmMakeAdminDialog(string username, string groupName, string roleLabel)
    {
        var article = string.Equals(roleLabel, "Admin", StringComparison.OrdinalIgnoreCase) ? "an" : "a";

        var dialog = CreateChatDialog(
            $"Make {roleLabel}?",
            $"Are you sure you want to make {username} {article} {roleLabel} in {groupName}?",
            out var panel);

        dialog.Width = 380;
        dialog.MinWidth = 0;
        dialog.MinHeight = 0;
        dialog.Height = double.NaN;
        dialog.SizeToContent = SizeToContent.Height;

        if (dialog.Content is FrameworkElement root)
        {
            root.Width = double.NaN;
            root.Height = double.NaN;
            root.MinWidth = 0;
            root.MinHeight = 0;
        }

        var warning = new TextBlock
        {
            Text = "They will be able to manage members, group settings, and tasks. This action cannot be undone.",
            Foreground = DialogBrush("BrushE54876", "#E54876"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 20)
        };

        panel.Children.Add(warning);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        bool confirmed = false;

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var confirm = CreateDialogButton($"Make {roleLabel}", true);
        confirm.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
        return confirmed;
    }

    private async Task ShowGroupMembersDialogAsync(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        var (membersTitle, loadingLabel, addBtnLabel) = chat.Type switch
        {
            "Channel" => ("Subscribers", "Loading subscribers...", "Add subscriber"),
            "Study group" => ("Students", "Loading students...", "Add student"),
            _ => ("Members", "Loading members...", "Add member")
        };

        var dialog = CreateChatDialog(membersTitle, chat.Name, out var panel);
        dialog.Height = 420;
        dialog.Width = 480;
        var statusText = new TextBlock
        {
            Text = loadingLabel,
            TextAlignment = TextAlignment.Center,
            FontSize = 14,
            Margin = new Thickness(0, 20, 0, 20)
        };
        statusText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");
        panel.Children.Add(statusText);

        var membersList = new ListBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            MaxHeight = 200,
            Visibility = Visibility.Collapsed
        };
        panel.Children.Add(membersList);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var addBtn = CreateDialogButton(addBtnLabel, true);
        addBtn.Click += (_, _) =>
        {
            dialog.Close();
            ShowAddMemberDialog(chat);
        };

        var closeBtn = CreateDialogButton("Close", false);
        closeBtn.IsCancel = true;

        addBtn.Visibility = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
        buttons.Children.Add(addBtn);
        buttons.Children.Add(closeBtn);
        panel.Children.Add(buttons);

        async Task LoadMembersAsync()
        {
            var res = await UchatClientService.Instance.GetGroupMembersAsync(chatId);
            if (!res.Success || res.Members is null)
            {
                statusText.Text = res.Error ?? "Failed to load members.";
                return;
            }

            statusText.Visibility = Visibility.Collapsed;
            membersList.Visibility = Visibility.Visible;

            bool currentUserIsAdmin = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase);
            int? currentUserId = UchatClientService.Instance.CurrentUserId;

            addBtn.Visibility = currentUserIsAdmin ? Visibility.Visible : Visibility.Collapsed;
            membersList.Items.Clear();
            foreach (var m in res.Members)
            {
                var row = new Border
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    CornerRadius = new CornerRadius(8)
                };
                row.SetResourceReference(Border.BackgroundProperty, "Brush381019");

                var isAdmin = string.Equals(m.Role, "Admin", StringComparison.OrdinalIgnoreCase);
                var roleLabel = GetRoleDisplayName(m.Role, chat.Type);

                var rowGrid = new Grid();

                var leftStack = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var statusDot = new System.Windows.Shapes.Ellipse
                {
                    Width = 9,
                    Height = 9,
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Fill = StatusStyle.DotBrush(m.IsOnline, m.Status),
                    ToolTip = StatusStyle.Label(m.IsOnline, m.Status)
                };
                leftStack.Children.Add(statusDot);

                var nameBlock = new TextBlock
                {
                    Text = m.Username,
                    FontSize = 14,
                    FontWeight = FontWeights.Medium,
                    Foreground = DialogBrush("BrushFFF5F6", "#FFF5F6"),
                    VerticalAlignment = VerticalAlignment.Center
                };

                var roleText = new TextBlock
                {
                    Text = roleLabel,
                    FontSize = 11,
                    FontWeight = isAdmin ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isAdmin
                        ? Brushes.White
                        : DialogBrush("BrushFFF5F6", "#FFF5F6"),
                    VerticalAlignment = VerticalAlignment.Center
                };

                var roleBadge = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = isAdmin
                        ? DialogBrush("Brush900D30", "#900D30")
                        : DialogBrush("Brush591426", "#591426"),
                    BorderThickness = isAdmin ? new Thickness(0) : new Thickness(1),
                    BorderBrush = isAdmin
                        ? Brushes.Transparent
                        : DialogBrush("Brush65303D", "#65303D"),
                    Child = roleText
                };

                leftStack.Children.Add(nameBlock);
                leftStack.Children.Add(roleBadge);

                var rightStack = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var dateBlock = new TextBlock
                {
                    Text = m.JoinedAtUtc.ToLocalTime().ToString("dd.MM HH:mm"),
                    FontSize = 12,
                    Foreground = DialogBrush("BrushC6A4AD", "#C6A4AD"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                rightStack.Children.Add(dateBlock);

                if (currentUserIsAdmin && m.UserId != currentUserId && !isAdmin)
                {
                    var member = m;
                    var rowBorder = row;
                    var makeRoleLabel = chat.Type == "Study group" ? "Make Teacher" : "Make Admin";

                    var makeAdminBtn = new System.Windows.Controls.Button
                    {
                        Content = makeRoleLabel,
                        FontSize = 12,
                        Padding = new Thickness(8, 5, 8, 5),
                        Margin = new Thickness(10, 0, 0, 0),
                        Background = DialogBrush("Brush900D30", "#900D30"),
                        Foreground = Brushes.White,
                        BorderBrush = DialogBrush("Brush900D30", "#900D30"),
                        BorderThickness = new Thickness(1),
                        Cursor = System.Windows.Input.Cursors.Hand,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    var removeBtn = new System.Windows.Controls.Button
                    {
                        Content = "Remove",
                        FontSize = 12,
                        Padding = new Thickness(8, 5, 8, 5),
                        Margin = new Thickness(6, 0, 0, 0),
                        Background = DangerBg,
                        Foreground = Brushes.White,
                        BorderBrush = DangerBorder,
                        BorderThickness = new Thickness(1),
                        Cursor = System.Windows.Input.Cursors.Hand,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    makeAdminBtn.Click += async (_, _) =>
                    {
                        var newRoleLabel = GetRoleDisplayName("Admin", chat.Type);
                        if (!ConfirmMakeAdminDialog(member.Username, chat.Name, newRoleLabel))
                            return;
                        makeAdminBtn.IsEnabled = false;
                        removeBtn.IsEnabled = false;

                        var roleRes = await UchatClientService.Instance.UpdateMemberRoleAsync(chat.Id, member.UserId, "Admin");
                        if (!roleRes.Success)
                        {
                            makeAdminBtn.IsEnabled = true;
                            removeBtn.IsEnabled = true;
                            ShowError(roleRes.Error ?? "Failed to update role.");
                            return;
                        }

                        var newLabel = GetRoleDisplayName("Admin", chat.Type);
                        roleText.Text = newLabel;
                        roleText.Foreground = Brushes.White;
                        roleText.FontWeight = FontWeights.SemiBold;
                        roleBadge.Background = DialogBrush("Brush900D30", "#900D30");
                        roleBadge.BorderThickness = new Thickness(0);

                        rightStack.Children.Remove(makeAdminBtn);
                        rightStack.Children.Remove(removeBtn);
                        ShowCompactToast($"{member.Username} is now {newLabel}");
                    };

                    removeBtn.Click += async (_, _) =>
                    {
                        if (!ConfirmRemoveMemberDialog(member.Username, chat.Name))
                            return;

                        removeBtn.IsEnabled = false;
                        var removeRes = await UchatClientService.Instance.RemoveGroupMemberAsync(chat.Id, member.UserId);
                        if (!removeRes.Success)
                        {
                            removeBtn.IsEnabled = true;
                            ShowError(removeRes.Error ?? "Failed to remove member.");
                            return;
                        }

                        membersList.Items.Remove(rowBorder);
                    };

                    rightStack.Children.Add(makeAdminBtn);
                    rightStack.Children.Add(removeBtn);
                }

                rowGrid.Children.Add(leftStack);
                rowGrid.Children.Add(rightStack);
                row.Child = rowGrid;

                membersList.Items.Add(row);
            }
        }

        void OnRoleUpdated(MemberRoleUpdatedDto dto)
        {
            if (dto.ChatId != chatId)
                return;

            Dispatcher.InvokeAsync(async () =>
            {
                if (dto.TargetUserId == UchatClientService.Instance.CurrentUserId)
                    chat.Role = dto.Role;

                await LoadMembersAsync();
            });
        }

        dialog.Loaded += async (_, _) =>
        {
            UchatClientService.Instance.MemberRoleUpdated += OnRoleUpdated;
            await LoadMembersAsync();
        };

        dialog.Closed += (_, _) =>
        {
            UchatClientService.Instance.MemberRoleUpdated -= OnRoleUpdated;
        };

        dialog.ShowDialog();
    }

    private void ShowAddMemberDialog(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        var (addTitle, addError) = chat.Type switch
        {
            "Channel" => ("Add subscriber", "Failed to add subscriber."),
            "Study group" => ("Add student", "Failed to add student."),
            _ => ("Add member", "Failed to add member.")
        };

        var dialog = CreateChatDialog(
            addTitle,
            $"Enter username to add to {chat.Name}.",
            out var panel);

        var input = new TextBox
        {
            Height = 40,
            FontSize = 15,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 8)
        };
        ApplyChatTheme(input);
        panel.Children.Add(input);

        var errorText = new TextBlock
        {
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8)
        };
        errorText.SetResourceReference(TextBlock.ForegroundProperty, "BrushF04B70");
        panel.Children.Add(errorText);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var add = CreateDialogButton("Add", true);
        add.IsDefault = true;
        add.Click += async (_, _) =>
        {
            string username = input.Text.Trim();
            if (string.IsNullOrEmpty(username))
            {
                errorText.Text = "Enter a username.";
                errorText.Visibility = Visibility.Visible;
                return;
            }

            add.IsEnabled = false;
            try
            {
                var res = await UchatClientService.Instance.AddGroupMemberAsync(chatId, username);
                if (!res.Success)
                {
                    errorText.Text = res.Error ?? addError;
                    errorText.Visibility = Visibility.Visible;
                    return;
                }

                dialog.Close();
                _ = ShowGroupMembersDialogAsync(chat);
            }
            finally
            {
                add.IsEnabled = true;
            }
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(add);
        panel.Children.Add(buttons);

        dialog.Loaded += (_, _) => input.Focus();
        dialog.ShowDialog();
    }

    private void ShowLeaveGroupDialog(ChatEntry chat)
    {
        if (chat.ChatId is not int chatId)
            return;

        bool isChannel = chat.Type == "Channel";
        var isAdmin = string.Equals(chat.Role, "Admin", StringComparison.OrdinalIgnoreCase);
        var entityWord = isChannel ? "channel" : "group";
        var memberWord = isChannel ? "subscriber" : "member";
        var subtitle = isAdmin
            ? $"Leave \"{chat.Name}\"? Admin role will pass to the next {memberWord} (or the {entityWord} will be deleted if you are the last {memberWord})."
            : $"Are you sure you want to leave \"{chat.Name}\"?";

        var dialog = CreateChatDialog(isChannel ? "Leave channel" : "Leave group", subtitle, out var panel);
        var errorText = new TextBlock
        {
            FontSize = 12,
            Foreground = DialogBrush("BrushF04B70", "#F04B70"),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 10)
        };
        panel.Children.Add(errorText);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancel = CreateDialogButton("Cancel", false);
        cancel.IsCancel = true;

        var leave = CreateDialogButton("Leave", danger: true);
        leave.Click += async (_, _) =>
        {
            errorText.Visibility = Visibility.Collapsed;
            leave.IsEnabled = false;

            try
            {
                var res = await UchatClientService.Instance.LeaveGroupAsync(chatId);
                if (!res.Success)
                {
                    errorText.Text = res.Error ?? "Failed to leave group.";
                    errorText.Visibility = Visibility.Visible;
                    return;
                }

                RemoveChatFromUi(chatId);
                dialog.Close();
            }
            finally
            {
                leave.IsEnabled = true;
            }
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(leave);
        panel.Children.Add(buttons);

        dialog.ShowDialog();
    }

}
