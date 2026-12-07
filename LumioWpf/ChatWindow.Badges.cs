using System.Windows;
using System.Windows.Controls;

namespace LumioWpf;

public partial class ChatWindow
{
    public void SetNavigationBadge(string section, int count)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => SetNavigationBadge(section, count));
            return;
        }

        Border? badge = section switch
        {
            "Chats" => ChatsBadge,
            "Schedule" => ScheduleBadge,
            "Tasks" => TasksBadge,
            _ => null
        };

        TextBlock? label = section switch
        {
            "Chats" => ChatsBadgeCount,
            "Schedule" => ScheduleBadgeCount,
            "Tasks" => TasksBadgeCount,
            _ => null
        };

        if (badge == null || label == null)
            return;

        label.Text = count > 99 ? "99+" : count.ToString();

        badge.Visibility = count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }
}