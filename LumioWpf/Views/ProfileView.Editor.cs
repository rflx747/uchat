using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using LumioWpf.Services;
using Microsoft.Win32;
using Uchat.Shared.Contracts;

namespace LumioWpf.Views;

public partial class ProfileView
{
    private sealed class ProfileDraft
    {
        public string Name = "";
        public string Status = "Online";
        public string Description = "";
        public string Role = "";
        public string University = "";
        public string Group = "";
    }

    private static readonly Dictionary<string, ProfileDraft> profiles = new();

    internal static void InitializeProfile(
        string username,
        string name,
        string description,
        string role,
        string university,
        string group,
        string avatar)
    {
        profiles[username] = new ProfileDraft
        {
            Name = string.IsNullOrWhiteSpace(name) ? username : name,
            Description = description,
            Role = role,
            University = university,
            Group = group,
            Status = "Online"
        };
    }

    internal static string GetDisplayName(string username)
    {
        if (UchatClientService.Instance.CurrentProfile is { } server &&
            string.Equals(username, UchatClientService.Instance.CurrentUsername, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(server.DisplayName))
        {
            return server.DisplayName;
        }

        if (profiles.TryGetValue(username, out var draft) &&
            !string.IsNullOrWhiteSpace(draft.Name))
        {
            return draft.Name;
        }

        return username;
    }

    private string Username =>
        UchatClientService.Instance.CurrentUsername ?? "";

    private ProfileDraft Draft
    {
        get
        {
            if (!profiles.TryGetValue(Username, out var draft))
            {
                draft = new ProfileDraft { Name = Username };
                profiles[Username] = draft;
            }

            if (UchatClientService.Instance.CurrentProfile is { } server)
            {
                draft.Name = string.IsNullOrWhiteSpace(server.DisplayName) ? Username : server.DisplayName;
                draft.Description = server.Description;
                draft.Role = server.Role;
                draft.University = server.University;
                draft.Group = server.Group;
            }

            return draft;
        }
    }

    private void RefreshProfile()
    {
        var draft = Draft;

        ProfileName.Text = string.IsNullOrWhiteSpace(draft.Name)
            ? Username : draft.Name;

        ProfileUsername.Text = "@" + Username;
        var currentStatus = UchatClientService.Instance.CurrentStatus;
        ProfileStatus.Text = StatusStyle.ProfileLabel(currentStatus);
        ProfileStatusDot.Fill = StatusStyle.DotBrush(true, currentStatus);
        ProfileDescription.Text = EmptyValue(draft.Description, "No description yet.");
        ProfileRole.Text = EmptyValue(draft.Role, "Not specified");
        ProfileUniversity.Text = EmptyValue(draft.University, "Not specified");
        ProfileGroup.Text = EmptyValue(draft.Group, "Not specified");

        _ = RefreshProfileAvatarAsync();
    }

    private async Task RefreshProfileAvatarAsync()
    {
        int? userId = UchatClientService.Instance.CurrentUserId;
        if (userId is not int uid || uid <= 0)
        {
            AvatarBrush.ImageSource = null;
            DefaultAvatar.Visibility = Visibility.Visible;
            return;
        }

        var img = await AvatarService.Instance.GetAvatarAsync(uid);
        if (img is not null)
        {
            AvatarBrush.ImageSource = img;
            DefaultAvatar.Visibility = Visibility.Collapsed;
        }
        else
        {
            AvatarBrush.ImageSource = null;
            DefaultAvatar.Visibility = Visibility.Visible;
        }
    }

    private static string EmptyValue(string value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;

    private async void EditProfile_Click(object sender, RoutedEventArgs e)
    {
        var draft = Draft;
        string? newAvatarBase64 = null;
        bool avatarRemoved = false;
        bool hasServerAvatar = UchatClientService.Instance.CurrentAvatarVersion > 0;

        var dialog = new Window
        {
            Owner = Window.GetWindow(this),
            Title = "Edit profile",
            Width = Math.Min(760, SystemParameters.WorkArea.Width - 40),
            SizeToContent = SizeToContent.Height,
            MaxHeight = SystemParameters.WorkArea.Height - 40,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = System.Windows.Media.Brushes.Transparent,
            ShowInTaskbar = false
        };

        dialog.SetResourceReference(
            Control.ForegroundProperty, "BrushFFF5F6");

        var root = new Grid();

        root.RowDefinitions.Add(
            new RowDefinition { Height = GridLength.Auto });

        root.RowDefinitions.Add(
            new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        root.RowDefinitions.Add(
            new RowDefinition { Height = GridLength.Auto });

        var header = new Grid
        {
            Margin = new Thickness(0, 0, 0, 16)
        };

        header.Children.Add(new TextBlock
        {
            Text = "Edit profile",
            FontSize = 28,
            FontWeight = FontWeights.Light,
            VerticalAlignment = VerticalAlignment.Center
        });

        root.Children.Add(header);

        var panel = new StackPanel
        {
            Margin = new Thickness(0, 0, 12, 0)
        };

        Border Card(string title, out StackPanel body)
        {
            body = new StackPanel();

            body.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, 0, 8),
                Child = body
            };

            card.SetResourceReference(
                Border.BackgroundProperty, "Brush381019");

            card.SetResourceReference(
                Border.BorderBrushProperty, "Brush65303D");

            return card;
        }

        TextBox Field(
            Panel target,
            string label,
            string value,
            bool multiline = false)
        {
            target.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 5)
            });

            var input = new TextBox
            {
                Text = value,
                Style = (Style)FindResource("PageInput"),
                AcceptsReturn = multiline,
                TextWrapping = TextWrapping.Wrap,
                Height = multiline ? 64 : 34,
                Margin = new Thickness(0, 0, 0, 8)
            };

            target.Children.Add(input);
            return input;
        }

        Grid TwoColumns(
            Panel target,
            out StackPanel left,
            out StackPanel right)
        {
            var grid = new Grid();

            grid.ColumnDefinitions.Add(
                new ColumnDefinition());

            grid.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(14) });

            grid.ColumnDefinitions.Add(
                new ColumnDefinition());

            left = new StackPanel();
            right = new StackPanel();

            Grid.SetColumn(right, 2);

            grid.Children.Add(left);
            grid.Children.Add(right);
            target.Children.Add(grid);

            return grid;
        }

        TwoColumns(panel, out var personalColumn, out var educationColumn);

        var personalCard = Card("Personal information", out var personal);
        personalColumn.Children.Add(personalCard);

        var avatarRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 8)
        };

        var avatarGrid = new Grid
        {
            Width = 64,
            Height = 64
        };

        var avatarBackground = new System.Windows.Shapes.Ellipse();

        avatarBackground.SetResourceReference(
            System.Windows.Shapes.Shape.FillProperty,
            "Brush591426");

        avatarGrid.Children.Add(avatarBackground);

        var initial = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(draft.Name)
                ? "?"
                : draft.Name.Substring(0, 1).ToUpper(),
            FontSize = 30,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        avatarGrid.Children.Add(initial);

        var previewBrush = new System.Windows.Media.ImageBrush
        {
            Stretch = System.Windows.Media.Stretch.UniformToFill
        };

        avatarGrid.Children.Add(
            new System.Windows.Shapes.Ellipse
            {
                Fill = previewBrush
            });

        avatarRow.Children.Add(avatarGrid);

        var avatarActions = new StackPanel
        {
            Margin = new Thickness(18, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        var avatarButton = new Button
        {
            Content = "Change avatar",
            Style = (Style)FindResource("PageButton"),
            MinWidth = 130
        };

        var removeAvatar = new Button
        {
            Content = "Remove avatar",
            Style = (Style)FindResource("PageButton"),
            Margin = new Thickness(0, 6, 0, 0),
            IsEnabled = hasServerAvatar
        };

        if (UchatClientService.Instance.CurrentUserId is int currentUid && hasServerAvatar)
        {
            var existingImg = await AvatarService.Instance.GetAvatarAsync(currentUid);
            if (existingImg is not null)
            {
                previewBrush.ImageSource = existingImg;
                initial.Visibility = Visibility.Collapsed;
                removeAvatar.IsEnabled = true;
            }
        }

        avatarButton.Click += (_, _) =>
        {
            var picker = new OpenFileDialog
            {
                Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",
                CheckFileExists = true
            };

            if (picker.ShowDialog(dialog) != true)
                return;

            try
            {
                var cropper = new AvatarCropWindow(picker.FileName) { Owner = dialog };
                if (cropper.ShowDialog() != true || string.IsNullOrEmpty(cropper.EncodedBase64))
                    return;

                newAvatarBase64 = cropper.EncodedBase64;
                previewBrush.ImageSource = cropper.PreviewImage;
                initial.Visibility = Visibility.Collapsed;
                removeAvatar.IsEnabled = true;
                avatarRemoved = false;
            }
            catch
            {
                MessageBox.Show(dialog, "Unable to open this image.", "Lumio");
            }
        };

        removeAvatar.Click += (_, _) =>
        {
            newAvatarBase64 = null;
            avatarRemoved = true;
            previewBrush.ImageSource = null;
            initial.Visibility = Visibility.Visible;
            removeAvatar.IsEnabled = false;
        };

        avatarActions.Children.Add(avatarButton);
        avatarActions.Children.Add(removeAvatar);

        avatarRow.Children.Add(avatarActions);
        personal.Children.Add(avatarRow);

        var name = Field(personal, "Display name", draft.Name);

        var usernameInput = Field(personal, "Username", Username);
        usernameInput.IsReadOnly = false;
        usernameInput.ToolTip = "Enter a unique username, 3-32 characters.";

        name.TextChanged += (_, _) =>
        {
            initial.Text = string.IsNullOrWhiteSpace(name.Text)
                ? "?"
                : name.Text.Trim().Substring(0, 1).ToUpper();
        };

        personal.Children.Add(new TextBlock
        {
            Text = "Status",
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 5)
        });

        var status = new ComboBox
        {
            Height = 38,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 8),
            ItemsSource = new[]
            {
                "Online",
                "Away",
                "Do not disturb",
                "Invisible"
            }
        };

        status.SelectedItem = StatusStyle.ProfileLabel(UchatClientService.Instance.CurrentStatus);

        if (status.SelectedIndex < 0)
            status.SelectedIndex = 0;

        personal.Children.Add(status);

        var educationCard = Card("Education", out var education);
        educationColumn.Children.Add(educationCard);

        personalCard.SizeChanged += (_, _) =>
        {
            educationCard.MinHeight = personalCard.ActualHeight;
        };

        var university = Field(
            education, "University", draft.University);

        var role = Field(education, "Role", draft.Role);
        var group = Field(education, "Group", draft.Group);

        panel.Children.Add(
            Card("About me", out var about));

        var description = new TextBox
        {
            Text = draft.Description,
            Style = (Style)FindResource("PageInput"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 64,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0)
        };

        about.Children.Add(description);

        var scroll = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var footer = new StackPanel
        {
            Margin = new Thickness(0, 12, 0, 0)
        };

        var separator = new Border
        {
            Height = 1,
            Margin = new Thickness(0, 0, 0, 10)
        };

        separator.SetResourceReference(
            Border.BackgroundProperty, "Brush65303D");

        footer.Children.Add(separator);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancel = new Button
        {
            Content = "Cancel",
            Style = (Style)FindResource("PageButton"),
            IsCancel = true,
            MinWidth = 90,
            Margin = new Thickness(0, 0, 10, 0)
        };

        var save = new Button
        {
            Content = "Save changes",
            Style = (Style)FindResource("PrimaryButton"),
            MinWidth = 140
        };

        save.Click += async (_, _) =>
        {
            var oldUsername = Username;
            var newUsername = usernameInput.Text.Trim();

            if (newUsername != oldUsername &&
                (newUsername.Length < 3 ||
                 newUsername.Length > 32 ||
                 newUsername.Any(char.IsWhiteSpace)))
            {
                usernameInput.ToolTip = "Use 3-32 characters without spaces.";
                usernameInput.Focus();
                MessageBox.Show(
                    dialog,
                    "Username must contain 3-32 characters without spaces.",
                    "Lumio");
                return;
            }

            save.IsEnabled = false;
            cancel.IsEnabled = false;
            usernameInput.IsEnabled = false;

            try
            {
                if (newUsername != oldUsername)
                {
                    var result = await UchatClientService.Instance
                        .UpdateUsernameAsync(newUsername);

                    if (!result.Success)
                    {
                        MessageBox.Show(
                            dialog,
                            result.Error ?? "Unable to update username.",
                            "Lumio");
                        return;
                    }

                    profiles.Remove(oldUsername);
                    profiles[Username] = draft;
                }

                if (!string.IsNullOrEmpty(newAvatarBase64))
                {
                    var uploadRes = await UchatClientService.Instance.UploadAvatarAsync(newAvatarBase64);
                    if (!uploadRes.Success)
                    {
                        MessageBox.Show(dialog, uploadRes.Error ?? "Failed to upload avatar.", "Lumio");
                        return;
                    }
                }
                else if (avatarRemoved && hasServerAvatar)
                {
                    var delRes = await UchatClientService.Instance.DeleteAvatarAsync();
                    if (!delRes.Success)
                    {
                        MessageBox.Show(dialog, delRes.Error ?? "Failed to remove avatar.", "Lumio");
                        return;
                    }
                }

                var chosenStatus = StatusStyle.Parse(status.SelectedItem?.ToString());
                if (chosenStatus != UchatClientService.Instance.CurrentStatus)
                {
                    var statusRes = await UchatClientService.Instance.SetStatusAsync(chosenStatus);
                    if (!statusRes.Success)
                    {
                        MessageBox.Show(dialog, statusRes.ErrorMessage ?? "Unable to update status.", "Lumio");
                        return;
                    }
                }

                var profileRes = await UchatClientService.Instance.UpdateProfileAsync(new ProfileDto(
                    name.Text.Trim(),
                    description.Text.Trim(),
                    role.Text.Trim(),
                    university.Text.Trim(),
                    group.Text.Trim()));
                if (!profileRes.Success)
                {
                    MessageBox.Show(dialog, profileRes.ErrorMessage ?? "Unable to save profile.", "Lumio");
                    return;
                }

                draft.Name = name.Text.Trim();
                draft.Description = description.Text.Trim();
                draft.Role = role.Text.Trim();
                draft.University = university.Text.Trim();
                draft.Group = group.Text.Trim();

                RefreshProfile();
                dialog.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog, ex.Message, "Lumio");
            }
            finally
            {
                save.IsEnabled = true;
                cancel.IsEnabled = true;
                usernameInput.IsEnabled = true;
            }
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(save);

        footer.Children.Add(buttons);

        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        var border = new Border
        {
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18),
            Child = root
        };

        border.SetResourceReference(
            Border.BackgroundProperty, "Brush26060D");

        border.SetResourceReference(
            Border.BorderBrushProperty, "Brush65303D");

        dialog.Content = border;
        dialog.ShowDialog();
    }
}