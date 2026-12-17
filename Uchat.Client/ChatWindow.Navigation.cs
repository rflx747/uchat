namespace LumioWpf;

public partial class ChatWindow
{
    public void NavigateToSection(string section)
    {
        ShowSection(section);
    }

    public void RefreshThemeIndicator()
    {
        UpdateThemeIcon();
    }
}
