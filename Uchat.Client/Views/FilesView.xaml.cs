using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LumioWpf.Services;
using Uchat.Shared.Contracts;

namespace LumioWpf.Views;

public sealed record ChatOption(int? ChatId, string Title);

public sealed class FileRow : INotifyPropertyChanged
{
    private static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };

    private static readonly HashSet<string> VideoExt = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v" };

    private static readonly HashSet<string> DocExt = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".rtf", ".odt", ".ods", ".csv", ".md" };

    private System.Windows.Media.ImageSource? _preview;

    public FileRow(FileItemDto dto)
    {
        Dto = dto;
        string ext = Path.GetExtension(dto.FileName);
        IsImage = ImageExt.Contains(ext);
        IsVideo = VideoExt.Contains(ext);
        IsDocument = DocExt.Contains(ext);
    }

    public FileItemDto Dto { get; }
    public bool IsImage { get; }
    public bool IsVideo { get; }
    public bool IsDocument { get; }
    public bool PreviewRequested { get; set; }

    public string FileName => Dto.FileName;
    public string ChatTitle => Dto.ChatTitle;
    public string FromText => $"from {Dto.Sender}";
    public string DateText => Dto.SentAtUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    public string SizeText => StorageService.FormatSize(Dto.Size);
    public string? Caption => Dto.Caption;

    public Wpf.Ui.Controls.SymbolRegular IconSymbol =>
        IsImage ? Wpf.Ui.Controls.SymbolRegular.Image24
        : IsVideo ? Wpf.Ui.Controls.SymbolRegular.Video24
        : Wpf.Ui.Controls.SymbolRegular.Document24;

    public System.Windows.Media.ImageSource? Preview
    {
        get => _preview;
        set
        {
            _preview = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Preview)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class FilesView : UserControl
{
    private readonly List<FileRow> _all = new();
    private readonly ObservableCollection<FileRow> _visible = new();
    private readonly Dictionary<int, System.Windows.Media.ImageSource> _previewCache = new();
    private string _category = "All files";
    private string? _error;
    private bool _loading;
    private bool _suppressFilterEvents;

    public FilesView()
    {
        InitializeComponent();
        SharedFilesList.ItemsSource = _visible;
        Loaded += async (_, _) => await ReloadAsync();
    }

    private async System.Threading.Tasks.Task ReloadAsync()
    {
        if (_loading)
            return;

        _loading = true;
        _error = null;
        CategoryTitle.Text = "Loading files...";
        CategoryDescription.Text = string.Empty;
        EmptyPanel.Visibility = Visibility.Visible;

        var res = await UchatClientService.Instance.GetFilesAsync();
        _loading = false;

        _all.Clear();
        if (res.Success && res.Files != null)
        {
            foreach (var dto in res.Files)
            {
                var row = new FileRow(dto);
                if (_previewCache.TryGetValue(dto.MessageId, out var cached))
                    row.Preview = cached;
                _all.Add(row);
            }
        }
        else
        {
            _error = res.Error ?? "Failed to load files.";
        }

        RebuildChatFilter();
        ApplyFilter();
    }

        private void RebuildChatFilter()
    {
        int? keep = (ChatFilterBox.SelectedItem as ChatOption)?.ChatId;

        _suppressFilterEvents = true;
        try
        {
            ChatFilterBox.Items.Clear();
            ChatFilterBox.Items.Add(new ChatOption(null, "All chats"));

            var options = _all
                .GroupBy(r => r.Dto.ChatId)
                .Select(g => new ChatOption(g.Key, g.First().ChatTitle))
                .OrderBy(o => o.Title, StringComparer.CurrentCultureIgnoreCase);

            foreach (var option in options)
                ChatFilterBox.Items.Add(option);

            ChatFilterBox.SelectedItem =
                ChatFilterBox.Items.OfType<ChatOption>().FirstOrDefault(o => o.ChatId == keep)
                ?? ChatFilterBox.Items[0];
        }
        finally
        {
            _suppressFilterEvents = false;
        }
    }

    private void ApplyFilter()
    {
        string query = FileSearch.Text?.Trim() ?? string.Empty;
        int? chatId = (ChatFilterBox.SelectedItem as ChatOption)?.ChatId;

        var filtered = _all.Where(r =>
        {
            bool categoryOk = _category switch
            {
                "Documents" => r.IsDocument,
                "Images" => r.IsImage,
                "Videos" => r.IsVideo,
                "Other" => !r.IsDocument && !r.IsImage && !r.IsVideo,
                _ => true
            };

            if (!categoryOk)
                return false;

            if (chatId.HasValue && r.Dto.ChatId != chatId.Value)
                return false;

            if (query.Length == 0)
                return true;

            return r.FileName.Contains(query, StringComparison.OrdinalIgnoreCase)
                   || r.ChatTitle.Contains(query, StringComparison.OrdinalIgnoreCase)
                   || r.Dto.Sender.Contains(query, StringComparison.OrdinalIgnoreCase);
        });

        IEnumerable<FileRow> ordered = SortBox.SelectedIndex switch
        {
            1 => filtered.OrderBy(r => r.Dto.SentAtUtc),
            2 => filtered.OrderBy(r => r.FileName, StringComparer.CurrentCultureIgnoreCase),
            3 => filtered.OrderByDescending(r => r.FileName, StringComparer.CurrentCultureIgnoreCase),
            4 => filtered.OrderByDescending(r => r.Dto.Size),
            5 => filtered.OrderBy(r => r.Dto.Size),
            _ => filtered.OrderByDescending(r => r.Dto.SentAtUtc)
        };

        _visible.Clear();
        foreach (var row in ordered)
            _visible.Add(row);

        if (_visible.Count > 0)
        {
            EmptyPanel.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyPanel.Visibility = Visibility.Visible;
        if (_error != null)
        {
            CategoryTitle.Text = "Could not load files";
            CategoryDescription.Text = _error;
        }
        else if (_all.Count == 0)
        {
            CategoryTitle.Text = "No files yet";
            CategoryDescription.Text = "Files from your conversations will appear here.";
        }
        else
        {
            CategoryTitle.Text = "Nothing found";
            CategoryDescription.Text = "Try another category, chat or search.";
        }
    }

    private void ChatFilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFilterEvents || !IsLoaded)
            return;

        ApplyFilter();
    }

    private void SortBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFilterEvents || !IsLoaded)
            return;

        ApplyFilter();
    }

    private void FileSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded)
            return;

        ApplyFilter();
    }

    private void Category_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button selected)
            return;

        if (selected.Parent is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                if (child is Button button)
                {
                    button.Style = (Style)FindResource(
                        button == selected
                            ? "PrimaryButton"
                            : "PageButton");
                }
            }
        }

        _category = selected.Content?.ToString() ?? "All files";
        ApplyFilter();
    }

    private async void FileRow_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not FileRow row)
            return;

        if ((!row.IsImage && !row.IsVideo) || row.Preview != null || row.PreviewRequested)
            return;

        if (Window.GetWindow(this) is not ChatWindow window)
            return;

        row.PreviewRequested = true;
        var image = await window.LoadFilePreviewAsync(row.Dto);
        if (image != null)
        {
            row.Preview = image;
            _previewCache[row.Dto.MessageId] = image;
        }
    }

    private async void FileRow_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 2)
            return;

        if ((sender as FrameworkElement)?.DataContext is not FileRow row)
            return;

        if (Window.GetWindow(this) is ChatWindow window)
            await window.OpenFileFromFilesTabAsync(row.Dto);
    }

    private async void GoToMessage_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FileRow row)
            return;

        if (Window.GetWindow(this) is ChatWindow window)
            await window.GoToMessageAsync(row.Dto.ChatId, row.Dto.MessageId);
    }

    private async void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FileRow row)
            return;

        if (Window.GetWindow(this) is ChatWindow window)
            await window.OpenFileFromFilesTabAsync(row.Dto);
    }

    private async void SaveFile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FileRow row)
            return;

        if (Window.GetWindow(this) is ChatWindow window)
            await window.SaveFileFromFilesTabAsync(row.Dto);
    }
}
