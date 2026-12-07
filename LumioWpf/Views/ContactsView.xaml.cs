using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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

        public static ContactItem FromDto(ContactDto dto) => new()
        {
            UserId = dto.UserId,
            Username = dto.Username,
            AddedAtUtc = dto.AddedAtUtc,
            IsOnline = dto.IsOnline
        };
    }

    private readonly List<ContactItem> contacts = new();
    private string currentFilter = "All";
    private bool isLoading;

    public ContactsView()
    {
        InitializeComponent();
        AllContactsButton.IsChecked = true;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UchatClientService.Instance.UserStatusChanged -= OnUserStatusChanged;
        UchatClientService.Instance.UserStatusChanged += OnUserStatusChanged;
        await LoadContactsAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        UchatClientService.Instance.UserStatusChanged -= OnUserStatusChanged;
    }

    private void OnUserStatusChanged(UserStatusChangedDto dto) =>
        Dispatcher.InvokeAsync(() =>
        {
            var contact = contacts.FirstOrDefault(c => c.UserId == dto.UserId);
            if (contact is null)
                return;

            contact.IsOnline = dto.IsOnline;
            RefreshContacts();
        });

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
                contacts.Add(ContactItem.FromDto(dto));

            RefreshContacts();
        }
        finally
        {
            isLoading = false;
        }
    }

    private void Filter_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton button)
        {
            currentFilter = button.Tag?.ToString() ?? "All";
            RefreshContacts();
        }
    }

    private void ContactSearch_Changed(object sender, TextChangedEventArgs e)
    {
        RefreshContacts();
    }

    private void RefreshContacts()
    {
        if (ContactCards == null || EmptyContactsPanel == null)
            return;

        AllCountText.Text = contacts.Count.ToString();
        OnlineCountText.Text = contacts.Count(c => c.IsOnline).ToString();

        FilterTitle.Text = currentFilter == "Online" ? "Online contacts" : "All contacts";

        string query = ContactSearch?.Text?.Trim() ?? string.Empty;

        var visible = contacts
            .Where(c =>
                (currentFilter == "All" || c.IsOnline) &&
                (query.Length == 0 || c.Username.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(c => c.IsOnline)
            .ThenBy(c => c.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ContactCards.Children.Clear();

        if (visible.Count == 0)
        {
            EmptyContactsText.Text = currentFilter == "Online"
                ? "No contacts online"
                : query.Length > 0
                    ? "No matching contacts"
                    : "No contacts yet";
            EmptyContactsPanel.Visibility = Visibility.Visible;
            return;
        }

        EmptyContactsPanel.Visibility = Visibility.Collapsed;

        foreach (var contact in visible)
            ContactCards.Children.Add(CreateContactCard(contact));
    }

    private Border CreateContactCard(ContactItem contact)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var avatarHost = new Grid
        {
            Width = 46,
            Height = 46,
            Margin = new Thickness(0, 0, 14, 0)
        };

        var avatarCircle = new Border
        {
            CornerRadius = new CornerRadius(23),
            BorderThickness = new Thickness(1)
        };
        avatarCircle.SetResourceReference(Border.BackgroundProperty, "Brush26060D");
        avatarCircle.SetResourceReference(Border.BorderBrushProperty, "BrushA53C57");

        var avatarIcon = new Wpf.Ui.Controls.SymbolIcon
        {
            Symbol = Wpf.Ui.Controls.SymbolRegular.Person24,
            FontSize = 23,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        avatarIcon.SetResourceReference(Control.ForegroundProperty, "BrushFFF5F6");
        avatarCircle.Child = avatarIcon;

        var statusDot = new Ellipse
        {
            Width = 12,
            Height = 12,
            StrokeThickness = 2,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        statusDot.SetResourceReference(
            Shape.FillProperty,
            contact.IsOnline ? "Brush55BF76" : "Brush65303D");
        statusDot.SetResourceReference(Shape.StrokeProperty, "Brush381019");

        avatarHost.Children.Add(avatarCircle);
        avatarHost.Children.Add(statusDot);
        Grid.SetColumn(avatarHost, 0);

        var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        var nameText = new TextBlock
        {
            Text = contact.Username,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold
        };
        nameText.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

        var statusRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 4, 0, 0)
        };

        var statusText = new TextBlock
        {
            Text = contact.IsOnline ? "Online" : "Offline",
            FontSize = 12,
            FontWeight = contact.IsOnline ? FontWeights.Medium : FontWeights.Normal
        };
        statusText.SetResourceReference(
            TextBlock.ForegroundProperty,
            contact.IsOnline ? "Brush55BF76" : "BrushC6A4AD");

        var addedText = new TextBlock
        {
            Text = $"  •  Added {contact.AddedAtUtc.ToLocalTime().ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}",
            FontSize = 12
        };
        addedText.SetResourceReference(TextBlock.ForegroundProperty, "BrushC6A4AD");

        statusRow.Children.Add(statusText);
        statusRow.Children.Add(addedText);

        infoStack.Children.Add(nameText);
        infoStack.Children.Add(statusRow);
        Grid.SetColumn(infoStack, 1);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        var messageBtn = CreateActionButton("Message", true);
        messageBtn.Click += async (_, _) =>
        {
            if (Window.GetWindow(this) is ChatWindow chatWindow)
                await chatWindow.StartChatWithUserAsync(contact.Username);
        };

        var removeBtn = CreateActionButton("Remove", false);
        removeBtn.Click += async (_, _) =>
        {
            removeBtn.IsEnabled = false;
            var res = await UchatClientService.Instance.RemoveContactAsync(contact.UserId);
            if (!res.Success)
            {
                removeBtn.IsEnabled = true;
                MessageBox.Show(Window.GetWindow(this), res.Error ?? "Failed to remove contact.", "Contacts");
                return;
            }

            contacts.RemoveAll(c => c.UserId == contact.UserId);
            RefreshContacts();
        };

        actions.Children.Add(messageBtn);
        actions.Children.Add(removeBtn);
        Grid.SetColumn(actions, 2);

        grid.Children.Add(avatarHost);
        grid.Children.Add(infoStack);
        grid.Children.Add(actions);

        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 10),
            Child = grid
        };
        card.SetResourceReference(Border.BackgroundProperty, "Brush381019");
        card.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

        return card;
    }

    private Button CreateActionButton(string title, bool primary)
    {
        var button = new Button
        {
            Content = title,
            MinWidth = 92,
            Height = 34,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 13,
            BorderThickness = new Thickness(1),
            Style = (Style)FindResource("ContactActionButtonStyle")
        };

        if (primary)
        {
            button.SetResourceReference(Control.BackgroundProperty, "Brush900D30");
            button.SetResourceReference(Control.BorderBrushProperty, "Brush900D30");
            button.Foreground = Brushes.White;
        }
        else
        {
            button.SetResourceReference(Control.BackgroundProperty, "Brush26060D");
            button.SetResourceReference(Control.BorderBrushProperty, "Brush65303D");
            button.SetResourceReference(Control.ForegroundProperty, "BrushFFF5F6");
        }

        return button;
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

        var cancel = CreateActionButton("Cancel", false);
        cancel.IsCancel = true;

        var add = CreateActionButton("Add", true);
        add.IsDefault = true;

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

            if (contacts.All(c => c.UserId != res.Contact.UserId))
                contacts.Add(ContactItem.FromDto(res.Contact));

            RefreshContacts();
            dialog.Close();
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(add);

        dialog.Loaded += (_, _) => input.Focus();
        dialog.ShowDialog();
    }
}