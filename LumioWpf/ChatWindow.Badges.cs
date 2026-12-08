using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using LumioWpf.Services;

namespace LumioWpf;

public partial class ChatWindow
{
    private static readonly string[] BadgeSections = { "Chats", "Schedule", "Tasks" };

    private readonly Dictionary<string, Ellipse> badges = new();
    private ReminderService? reminders;
    private string currentSection = "Chats";

    private void InitializeBadges()
    {
        foreach (var section in BadgeSections)
        {
            var panel = FindTabPanel(this, section);
            if (panel == null)
                continue;

            var dot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };

            dot.SetResourceReference(Shape.FillProperty, "BrushF04B70");

            panel.Children.Add(dot);
            badges[section] = dot;
        }
    }

    private static System.Windows.Controls.StackPanel? FindTabPanel(DependencyObject parent, string section)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is Wpf.Ui.Controls.Button { Tag: string tag, Content: System.Windows.Controls.StackPanel panel }
                && tag == section)
            {
                return panel;
            }

            var found = FindTabPanel(child, section);
            if (found != null)
                return found;
        }

        return null;
    }

    private void SetBadge(string section, bool visible)
    {
        if (badges.TryGetValue(section, out var dot))
            dot.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StartReminders()
    {
        reminders = new ReminderService(() => this);

        reminders.SectionAttention += section =>
        {
            if (section != currentSection)
                SetBadge(section, true);
        };

        reminders.Start();
    }

    private void StopReminders()
    {
        reminders?.Dispose();
        reminders = null;
    }
}
