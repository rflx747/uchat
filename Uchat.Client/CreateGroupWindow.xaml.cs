using System.Windows;
using Wpf.Ui.Controls;

namespace LumioWpf;

public partial class CreateGroupWindow : Window
{
    public string GroupName { get; private set; } = "";
    public bool IsStudyGroup { get; private set; }
    public bool IsChannel { get; private set; }
    public bool IsPublic { get; private set; } = true;
    public bool CommentsEnabled { get; private set; } = true;

    public CreateGroupWindow()
    {
        InitializeComponent();
    }

    private void GroupType_Checked(object sender, RoutedEventArgs e)
    {
        if (DialogTitleText == null || CreateButton == null || GroupNameInput == null)
            return;

        bool isChannel = ChannelGroup.IsChecked == true;
        bool isStudy = StudyGroup.IsChecked == true;

        Title = isChannel ? "Create channel" : "Create group";
        DialogTitleText.Text = isChannel ? "Create channel" : "Create group";
        DialogSubtitleText.Text = isChannel
            ? "Share updates with subscribers"
            : "Bring people together";
        NameLabelText.Text = isChannel ? "Channel name" : "Group name";
        GroupNameInput.PlaceholderText = isChannel ? "Enter channel name" : "Enter group name";
        GroupNameInput.Icon = new SymbolIcon
        {
            Symbol = isChannel
                ? SymbolRegular.Megaphone24
                : isStudy
                    ? SymbolRegular.HatGraduation24
                    : SymbolRegular.People24
        };
        CreateButton.Content = isChannel ? "Create channel" : "Create group";
        ErrorText.Text = string.Empty;

        if (ChannelOptionsPanel != null)
            ChannelOptionsPanel.Visibility = isChannel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(GroupNameInput.Text))
        {
            ErrorText.Text = ChannelGroup.IsChecked == true
                ? "Enter a channel name."
                : "Enter a group name.";
            return;
        }

        GroupName = GroupNameInput.Text.Trim();
        IsStudyGroup = StudyGroup.IsChecked == true;
        IsChannel = ChannelGroup.IsChecked == true;
        IsPublic = IsChannel && PublicChannelCheck.IsChecked == true;
        CommentsEnabled = IsChannel && AllowCommentsCheck.IsChecked == true;

        DialogResult = true;
    }
}
