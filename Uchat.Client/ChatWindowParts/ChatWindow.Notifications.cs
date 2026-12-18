using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LumioWpf.Services;

namespace LumioWpf;

public partial class ChatWindow
{
    private readonly Dictionary<TabItem, object?> notificationEmptyStates = new();
    private readonly Dictionary<TabItem, NotificationKind?> notificationTabs = new();

    internal void RefreshNotificationSoundIndicator()
    {
        bool enabled = LocalSettings.Current.Sounds;

        NotificationSoundIcon.Symbol = enabled
            ? Wpf.Ui.Controls.SymbolRegular.Alert24
            : Wpf.Ui.Controls.SymbolRegular.AlertOff24;

        NotificationSoundButton.ToolTip = enabled
            ? "Mute notification sounds"
            : "Unmute notification sounds";
    }

    private void NotificationSound_Click(object sender, RoutedEventArgs e)
    {
        var preferences = LocalSettings.Current;
        preferences.Sounds = !preferences.Sounds;
        preferences.Save();

        RefreshNotificationSoundIndicator();

        if (SectionHost.Content is Views.SettingsView settings)
            settings.RefreshNotificationSound();
    }

    private void InitializeNotificationCenter()
    {
        if (NotificationCenter.Child is not Border border || border.Child is not StackPanel stack)
            return;

        var tabs = stack.Children.OfType<TabControl>().FirstOrDefault();
        if (tabs == null)
            return;

        var items = tabs.Items.OfType<TabItem>().ToList();
        var kinds = new NotificationKind?[] { null, NotificationKind.Message, NotificationKind.Study };

        for (int i = 0; i < items.Count && i < kinds.Length; i++)
        {
            notificationEmptyStates[items[i]] = items[i].Content;
            notificationTabs[items[i]] = kinds[i];
        }

        NotificationLog.Changed += RefreshNotificationCenter;
        Closed += (_, _) => NotificationLog.Changed -= RefreshNotificationCenter;

        RefreshNotificationCenter();
    }

    private void RefreshNotificationCenter()
    {
        foreach (var (tab, kind) in notificationTabs)
        {
            var entries = NotificationLog.Entries
                .Where(e => kind == null || e.Kind == kind)
                .ToList();

            if (entries.Count == 0)
            {
                tab.Content = notificationEmptyStates[tab];
                continue;
            }

            var list = new StackPanel();

            foreach (var entry in entries)
            {
                var text = new TextBlock
                {
                    Text = entry.Text,
                    TextWrapping = TextWrapping.Wrap
                };
                text.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

                var time = new TextBlock
                {
                    Text = entry.Time.ToString("HH:mm"),
                    FontSize = 12,
                    Opacity = 0.6,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                time.SetResourceReference(TextBlock.ForegroundProperty, "BrushFFF5F6");

                var row = new Border
                {
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(0, 8, 0, 8),
                    Child = new StackPanel { Children = { text, time } }
                };
                row.SetResourceReference(Border.BorderBrushProperty, "Brush65303D");

                list.Children.Add(row);
            }

            tab.Content = new ScrollViewer
            {
                MaxHeight = 280,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 12, 0, 8),
                Content = list
            };
        }
    }
}
