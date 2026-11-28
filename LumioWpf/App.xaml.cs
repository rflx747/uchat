using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace LumioWpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ApplicationAccentColorManager.Apply(
            Color.FromRgb(144, 13, 48),
            ApplicationTheme.Dark
        );
    }
}
