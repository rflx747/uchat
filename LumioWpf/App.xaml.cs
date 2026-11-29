using System.Windows;
using System.Windows.Media;
using LumioWpf.Services;
using Wpf.Ui.Appearance;

namespace LumioWpf;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        ApplicationAccentColorManager.Apply(
            Color.FromRgb(158, 27, 74),
            ApplicationTheme.Dark
        );

        var autoLogin = await UchatClientService.Instance.TryAutoLoginAsync();

        Window startWindow = autoLogin is { Success: true }
            ? new ChatWindow()
            : new MainWindow();

        MainWindow = startWindow;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        startWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        UchatClientService.Instance.Disconnect();
        base.OnExit(e);
    }
}