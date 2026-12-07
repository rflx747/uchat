using System.Windows;
using System.Windows.Controls;

namespace LumioWpf.Views;

public partial class ContactsView : UserControl
{
    public ContactsView()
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

        CategoryDescription.Text = selected.Content?.ToString() switch
        {
            "Favorites" => "Your favorite contacts will appear here.",
            "Groups" => "Your groups will appear here.",
            _ => "Your contacts will appear here."
        };
    }
}