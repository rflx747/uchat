using System.Windows;
using System.Windows.Controls;

namespace LumioWpf.Views;

public partial class TasksView : UserControl
{
    public TasksView()
    {
        InitializeComponent();
        ActiveButton.IsChecked = true;
    }

    private void Category_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton button)
            return;

        if (CategoryTitle == null || EmptyTasksText == null)
            return;

        string category = button.Tag?.ToString() ?? "Active";

        CategoryTitle.Text = $"{category} tasks";
        EmptyTasksText.Text = $"No {category.ToLowerInvariant()} tasks";
    }
}
