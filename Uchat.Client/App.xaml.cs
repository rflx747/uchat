using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using LumioWpf.Services;
using Wpf.Ui.Appearance;

namespace LumioWpf;

public partial class App : Application
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;




        if (e.Args.Length != 2 || 
            string.IsNullOrWhiteSpace(e.Args[0]) || 
            !int.TryParse(e.Args[1].Trim(), out int port) || 
            port is < 1 or > 65535)
        {
            if (OperatingSystem.IsWindows())
            {
                AttachConsole(-1);
            }
            Console.WriteLine("Usage: ./uchat <server_ip> <port>");
            Shutdown(1);
            return;
        }

        UchatClientService.Instance.Host = e.Args[0].Trim();
        UchatClientService.Instance.Port = port;

        LumioWpf.Themes.ThemeManager.ApplyLoginTheme();

        var autoLogin = await UchatClientService.Instance.TryAutoLoginAsync();

        if (autoLogin is { Success: true })
            LumioWpf.Themes.ThemeManager.Restore();

        Window startWindow = autoLogin is { Success: true }
            ? new ChatWindow()
            : new MainWindow();

        MainWindow = startWindow;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        startWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        UchatClientService.Instance.Dispose();
        base.OnExit(e);
    }
}
