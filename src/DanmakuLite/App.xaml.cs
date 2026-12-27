namespace DanmakuLite;

/// <summary>负责单实例启动、桌面窗口初始化和应用退出。</summary>
public partial class App
{
    private SingleInstance? _instance;

    /// <inheritdoc/>
    protected override void OnStartup(StartupEventArgs e)
    {
        _instance = SingleInstance.TryStart("DanmakuLite");
        if (_instance == null)
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);
        MainWindow window = new();
        MainWindow = window;
        window.Show();
        _instance.Listen(() => Dispatcher.InvokeAsync(() =>
        {
            if (MainWindow == window && !Dispatcher.HasShutdownStarted)
            {
                window.RestoreWindow();
            }
        }));
    }

    /// <inheritdoc/>
    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}
