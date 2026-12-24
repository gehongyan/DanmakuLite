using System.Windows;

namespace DanmakuLite;

public partial class App : Application
{
    private SingleInstance? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        _instance = SingleInstance.TryStart("DanmakuLite");
        if (_instance == null)
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        _instance.Listen(() => Dispatcher.InvokeAsync(() =>
        {
            if (MainWindow == window && !Dispatcher.HasShutdownStarted) window.RestoreWindow();
        }));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}
