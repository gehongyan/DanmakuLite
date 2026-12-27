using System.Windows;

namespace DanmakuLite.Tests.Views;

// 同一个测试进程只创建一个 Application。在 STA 上加载真实的公共样式，不启动主窗口。
public sealed class WpfTestHost : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private readonly TaskCompletionSource<Application> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task InitializeAsync()
    {
        Thread thread = new(Run) { IsBackground = true, Name = "WPF controls" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return _ready.Task.WaitAsync(Timeout);
    }

    private void Run()
    {
        try
        {
            Application application = new()
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown,
                Resources = new ResourceDictionary
                {
                    Source = new Uri("/DanmakuLite;component/Themes/Controls.xaml", UriKind.Relative)
                }
            };
            application.Startup += (_, _) => _ready.SetResult(application);
            application.Run();
            _stopped.SetResult();
        }
        catch (Exception ex)
        {
            if (!_ready.TrySetException(ex))
            {
                _stopped.TrySetException(ex);
            }
        }
    }

    public async Task RunAsync(Action action)
    {
        Application application = await _ready.Task;
        await application.Dispatcher.InvokeAsync(action).Task.WaitAsync(Timeout);
    }

    // 单独命名并限制返回类型，避免将启动常驻任务的操作误判为需要等待任务结束。
    internal async Task<T> CreateAsync<T>(Func<T> factory) where T : FrameworkElement
    {
        Application application = await _ready.Task;
        return await application.Dispatcher.InvokeAsync(factory).Task.WaitAsync(Timeout);
    }

    public async Task RunTaskAsync(Func<Task> action)
    {
        Application application = await _ready.Task;
        await application.Dispatcher.InvokeAsync(action).Task.Unwrap().WaitAsync(Timeout);
    }

    public async Task DisposeAsync()
    {
        if (!_ready.Task.IsCompletedSuccessfully)
        {
            return;
        }

        Application application = await _ready.Task;
        await application.Dispatcher.InvokeAsync(application.Shutdown).Task.WaitAsync(Timeout);
        await _stopped.Task.WaitAsync(Timeout);
    }
}
