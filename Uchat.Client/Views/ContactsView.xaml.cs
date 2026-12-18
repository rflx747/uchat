using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf.Views;

public partial class ContactsView : UserControl
{
    private sealed class ContactItem
    {
        public int UserId { get; init; }
        public string Username { get; init; } = string.Empty;
        public DateTime AddedAtUtc { get; init; }
        public bool IsOnline { get; set; }
        public UserStatus Status { get; set; } = UserStatus.Online;
        public int AvatarVersion { get; set; }
        public ImageSource? AvatarImage { get; set; }

        public static ContactItem FromDto(ContactDto dto) => new()
        {
            UserId = dto.UserId,
            Username = dto.Username,
            AddedAtUtc = dto.AddedAtUtc,
            IsOnline = dto.IsOnline,
            Status = dto.Status,
            AvatarVersion = dto.AvatarVersion
        };
    }

    private readonly List<ContactItem> contacts = new();
    private ContactItem? selectedContact;
    private string currentFilter = "All";
    private bool isLoading;

    public ContactsView()
    {
        InitializeComponent();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UchatClientService.Instance.UserStatusChanged -= OnUserStatusChanged;
        UchatClientService.Instance.UserStatusChanged += OnUserStatusChanged;
        AvatarService.Instance.AvatarChanged -= OnAvatarChanged;
        AvatarService.Instance.AvatarChanged += OnAvatarChanged;
        UchatClientService.Instance.PrivacyChanged -= OnContactsPrivacyChanged;
        UchatClientService.Instance.PrivacyChanged += OnContactsPrivacyChanged;
        await LoadContactsAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        UchatClientService.Instance.UserStatusChanged -= OnUserStatusChanged;
        AvatarService.Instance.AvatarChanged -= OnAvatarChanged;
        UchatClientService.Instance.PrivacyChanged -= OnContactsPrivacyChanged;
    }

    private void OnUserStatusChanged(UserStatusChangedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var contact = contacts.FirstOrDefault(c => c.UserId == dto.UserId);
            if (contact is null)
                return;

            contact.Status = dto.Status;
            contact.IsOnline = dto.IsOnline;
            RefreshContacts();
        });

    private void OnAvatarChanged(int userId) =>
        _ = Dispatcher.InvokeAsync(async () =>
        {
            var contact = contacts.FirstOrDefault(c => c.UserId == userId);
            if (contact is null)
                return;

            contact.AvatarImage = await AvatarService.Instance.GetAvatarAsync(userId);
            RefreshContacts();
        });

    private void OnContactsPrivacyChanged() =>
        _ = Dispatcher.InvokeAsync(LoadContactsAsync);

    private async Task LoadContactAvatarAsync(ContactItem contact)
    {
        var img = await AvatarService.Instance.GetAvatarAsync(contact.UserId, contact.AvatarVersion);
        if (ReferenceEquals(contact.AvatarImage, img))
            return;

        contact.AvatarImage = img;
        RefreshContacts();
    }

    private async Task LoadContactsAsync()
    {
        if (isLoading)
            return;

        isLoading = true;
        try
        {
            var res = await UchatClientService.Instance.GetContactsAsync();
            if (!res.Success || res.Contacts is null)
                return;

            contacts.Clear();
            foreach (var dto in res.Contacts)
            {
                var item = ContactItem.FromDto(dto);
                contacts.Add(item);
                _ = LoadContactAvatarAsync(item);
            }

            if (selectedContact != null)
                selectedContact = contacts.FirstOrDefault(c => c.UserId == selectedContact.UserId);

            RefreshContacts();
        }
        finally
        {
            isLoading = false;
        }
    }

    private void Filter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button clicked)
            return;

        currentFilter = clicked.Tag?.ToString() ?? "All";

        AllFilterButton.Style = (Style)FindResource(
            currentFilter == "All" ? "PrimaryButton" : "PageButton");
        OnlineFilterButton.Style = (Style)FindResource(
            currentFilter == "Online" ? "PrimaryButton" : "PageButton");

        RefreshContacts();
    }

    private void ContactSearch_Changed(object sender, TextChangedEventArgs e)
    {
        RefreshContacts();
    }

    private void RefreshContacts()
    {
        if (ContactCards == null || EmptyContactsText == null)
            return;

        int allCount = contacts.Count;
        int onlineCount = contacts.Count(c => c.IsOnline);

        AllFilterButton.Content = allCount > 0 ? $"All ({allCount})" : "All";
        OnlineFilterButton.Content = onlineCount > 0 ? $"Online ({onlineCount})" : "Online";

        string query = ContactSearch?.Text?.Trim() ?? string.Empty;

        var visible = contacts
            .Where(c =>
                (currentFilter == "All" || c.IsOnline) &&
                (query.Length == 0 || c.Username.Contains(query, StringComparison.OrdinalIgnoreCase)) &&
                !UchatClientService.Instance.IsUserBlocked(c.UserId))
            .OrderByDescending(c => c.IsOnline)
            .ThenBy(c => c.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ContactCards.Children.Clear();

        if (visible.Count == 0)
        {
            EmptyContactsText.Text = currentFilter == "Online"
                ? "No contacts online right now."
                : query.Length > 0
                    ? "No matching contacts found."
                    : "Your contacts will appear here.";
            EmptyContactsText.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyContactsText.Visibility = Visibility.Collapsed;
            foreach (var contact in visible)
                ContactCards.Children.Add(CreateContactRow(contact));
        }

        UpdateDetailsPanel();
    }

    private Border CreateContactRow(ContactItem contact)
    {
        bool isSelected = selectedContact?.UserId == contact.UserId;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var avatarHost = new Grid
        {
            Width = 44,
            Height = 44,
            Margin = new Thickness(0, 0, 14, 0)
        };

        var avatarCircle = new Border
        {
            CornerRadius = new CornerRadius(22),
            BorderThickness = new Thickness(1)
        };
        avatarCircle.SetResourceReference(Border.BackgroundProperty, "Brush591426");
        avatarCircle.SetResourceReference(Border.BorderBrushProperty, "BrushA53C57");

        var avatarLayers = new Grid();

        var avatarIcon = new Wpf.Ui.Controls.SymbolIcon
        {
            Symbol = Wpf.Ui.Controls.SymbolRegular.Person24,
            FontSize = 22,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        avatarIcon.SetResourceReference(Control.ForegroundProperty, "BrushFFF5F6");
        avatarLayers.Children.Add(avatarIcon);

        if (contact.AvatarImage is not null)
        {
            avatarLayers.Children.Add(new Ellipse
            {
                Fill = new ImageBrush
                {
                    ImageSource = contact.AvatarImage,
                    Stretch = Stretch.UniformToFill
                }
            });
        }

        avatarCircle.Child = avatarLayers;

        var statusDot = new Ellipse
        {
            Width = 12,
            Height = 12,
            StrokeThickness = 2,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        statusDot.Fill = StatusStyle.DotBrush(contact.IsOnline, contact.Status);
        statusDot.SetResourceReference(Shape.StrokeProperty, "Brush381019");

        avatarHost.Children.Add(avatarCircle);
        avatarHost.Children.Add(statusDot);
        Grid.SetColumn(avatarHost, 0);
        avatarHost.Cursor = Cursors.Hand;
        avatarHost.ToolTip = "View profile";
        avatarHost.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            OpenUserProfile(contact.UserId);
        };


        var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        var nameText = new TextBlock
        {
            Text = contact.Username,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold
        };
        nameText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

        var statusText = new TextBlock
        {
            Text = StatusStyle.Label(contact.IsOnline, contact.Status),
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 0),
            FontWeight = contact.IsOnline ? FontWeights.Medium : FontWeights.Normal
        };
        statusText.Foreground = StatusStyle.TextBrush(contact.IsOnline, contact.Status);

        infoStack.Children.Add(nameText);
        infoStack.Children.Add(statusText);
        Grid.SetColumn(infoStack, 1);

        var chatBtn = new Button
        {
            Content = "Message",
            Height = 32,
            Padding = new Thickness(12, 0, 12, 0),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)FindResource("PrimaryButton")
        };
        chatBtn.Click += async (_, e) =>
        {
            e.Handled = true;
            if (Window.GetWindow(this) is ChatWindow chatWindow)
                await chatWindow.StartChatWithUserAsync(contact.Username);
        };
        Grid.SetColumn(chatBtn, 2);

        grid.Children.Add(avatarHost);
        grid.Children.Add(infoStack);
        grid.Children.Add(chatBtn);

        var row = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 8),
            Cursor = Cursors.Hand,
            Child = grid
        };

        row.SetResourceReference(
            Border.BackgroundProperty,
            isSelected ? "Brush591426" : "Brush381019");
        row.SetResourceReference(
            Border.BorderBrushProperty,
            isSelected ? "BrushF04B70" : "Brush65303D");

        row.MouseLeftButtonUp += (_, _) =>
        {
            selectedContact = contact;
            RefreshContacts();
        };

        return row;
    }

    private void UpdateDetailsPanel()
    {
        if (NoContactSelectedPanel == null || ContactDetailsPanel == null)
            return;

        if (selectedContact == null)
        {
            NoContactSelectedPanel.Visibility = Visibility.Visible;
            ContactDetailsPanel.Visibility = Visibility.Collapsed;
            SelectedAvatarBrush.ImageSource = null;
            return;
        }

        NoContactSelectedPanel.Visibility = Visibility.Collapsed;
        ContactDetailsPanel.Visibility = Visibility.Visible;

        SelectedAvatarBrush.ImageSource = selectedContact.AvatarImage;
        SelectedUsernameText.Text = selectedContact.Username;
        SelectedStatusText.Text = StatusStyle.Label(selectedContact.IsOnline, selectedContact.Status);
        SelectedStatusText.Foreground = StatusStyle.TextBrush(selectedContact.IsOnline, selectedContact.Status);
        SelectedStatusDot.Fill = StatusStyle.DotBrush(selectedContact.IsOnline, selectedContact.Status);

        SelectedAddedText.Text =
            $"Added {selectedContact.AddedAtUtc.ToLocalTime().ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}";
    }

    private async void SelectedMessage_Click(object sender, RoutedEventArgs e)
    {
        if (selectedContact == null)
            return;

        if (Window.GetWindow(this) is ChatWindow chatWindow)
            await chatWindow.StartChatWithUserAsync(selectedContact.Username);
    }

    private void OpenUserProfile(int userId)
    {
        var profileWindow = new UserProfileWindow(userId)
        {
            Owner = Window.GetWindow(this)
        };
        profileWindow.ShowDialog();
    }

    private void SelectedProfile_Click(object sender, RoutedEventArgs e)
    {
        if (selectedContact != null)
            OpenUserProfile(selectedContact.UserId);
    }

    private void SelectedProfile_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (selectedContact != null)
            OpenUserProfile(selectedContact.UserId);
    }

    private async void SelectedRemove_Click(object sender, RoutedEventArgs e)
    {
        if (selectedContact == null)
            return;

        var target = selectedContact;
        SelectedRemoveButton.IsEnabled = false;

        try
        {
            var res = await UchatClientService.Instance.RemoveContactAsync(target.UserId);
            if (!res.Success)
            {
                LumioWpf.NotificationWindow.Show(Window.GetWindow(this), res.Error ?? "Failed to remove contact.", "Contacts");
                return;
            }

            contacts.RemoveAll(c => c.UserId == target.UserId);
            selectedContact = null;
            RefreshContacts();
        }
        finally
        {
            SelectedRemoveButton.IsEnabled = true;
        }
    }

    private void AddContact_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel();

        var heading = new TextBlock
        {
            Text = "Add contact",
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8)
        };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

        var subtitle = new TextBlock
        {
            Text = "Enter the username of the user you want to add.",
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 18)
        };
        subtitle.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

        var input = new TextBox
        {
            Height = 40,
            FontSize = 15,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 8)
        };
        input.SetResourceReference(Control.BackgroundProperty, "Brush381019");
        input.SetResourceReference(Control.ForegroundProperty, "BrushFFF5F6");
        input.SetResourceReference(Control.BorderBrushProperty, "Brush65303D");

        var errorText = new TextBlock
        {
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 10)
        };
        errorText.SetResourceReference(TextBlock.ForegroundProperty, "BrushF04B70");

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };

        var cancel = new Button
        {
            Content = "Cancel",
            MinWidth = 92,
            Height = 36,
            Margin = new Thickness(8, 0, 0, 0),
            Style = (Style)FindResource("PageButton"),
            IsCancel = true
        };

        var add = new Button
        {
            Content = "Add",
            MinWidth = 92,
            Height = 36,
            Margin = new Thickness(8, 0, 0, 0),
            Style = (Style)FindResource("PrimaryButton"),
            IsDefault = true
        };

        panel.Children.Add(heading);
        panel.Children.Add(subtitle);
        panel.Children.Add(input);
        panel.Children.Add(errorText);
        panel.Children.Add(buttons);

        var border = new Border
        {
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24),
            Child = panel
        };
        border.SetResourceReference(Border.BackgroundProperty, "Brush26060D");
        border.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

        var dialog = new Window
        {
            Owner = Window.GetWindow(this),
            Title = "Add contact",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Content = border
        };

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
            errorText.Visibility = Visibility.Collapsed;

            var res = await UchatClientService.Instance.AddContactAsync(username);
            if (!res.Success || res.Contact is null)
            {
                errorText.Text = res.Error ?? "Failed to add contact.";
                errorText.Visibility = Visibility.Visible;
                add.IsEnabled = true;
                return;
            }

            var existing = contacts.FirstOrDefault(c => c.UserId == res.Contact.UserId);
            if (existing is null)
            {
                existing = ContactItem.FromDto(res.Contact);
                contacts.Add(existing);
                _ = LoadContactAvatarAsync(existing);
            }

            selectedContact = existing;
            RefreshContacts();
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(add);

        dialog.Loaded += (_, _) => input.Focus();
        dialog.ShowDialog();
    }
}
