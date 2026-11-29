using System.Windows;

namespace LumioWpf;

public partial class CreateGroupWindow : Window
{
    public string GroupName { get; private set; } = "";
    public bool IsStudyGroup { get; private set; }

    public CreateGroupWindow()
    {
        InitializeComponent();
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(GroupNameInput.Text))
        {
            ErrorText.Text = "Enter a group name.";
            return;
        }

        GroupName = GroupNameInput.Text.Trim();
        IsStudyGroup = StudyGroup.IsChecked == true;

        DialogResult = true;
    }
}
