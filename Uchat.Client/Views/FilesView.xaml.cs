using System.Windows;
using System.Windows.Controls;

namespace LumioWpf.Views;

public partial class FilesView : UserControl
{
    public FilesView()
    {
        InitializeComponent();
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

        var category = selected.Content?.ToString() ?? "All files";

        CategoryTitle.Text = category == "All files"
            ? "Your shared files"
            : category;

        CategoryDescription.Text = category switch
        {
            "Documents" => "Shared documents will appear here.",
            "Images" => "Shared images will appear here.",
            "Videos" => "Shared videos will appear here.",
            "Other" => "Other shared files will appear here.",
            _ => "Files from your conversations will appear here."
        };
    }
}
