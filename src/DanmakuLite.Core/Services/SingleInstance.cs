namespace DanmakuLite.Services;

internal sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _activate;
    private readonly Lock _gate = new();
    private Thread? _listener;
    private volatile bool _disposed;

    private SingleInstance(EventWaitHandle activate) => _activate = activate;

    internal static SingleInstance? TryStart(string name)
    {
        // 创建即抢占。即使主窗口还在初始化，自动重置事件也会保留一次显示请求。
        NamedWaitHandleOptions scope = new()
        { CurrentUserOnly = true, CurrentSessionOnly = true };
        EventWaitHandle signal = new(false, EventResetMode.AutoReset, name + ".Activate", scope, out bool first);
        if (first)
        {
            return new SingleInstance(signal);
        }

        using (signal)
        {
            signal.Set();
        }

        return null;
    }

    internal void Listen(Action activate)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_listener != null)
            {
                throw new InvalidOperationException("已在监听窗口唤回请求。");
            }

            // 线程池注销通知可能早于底层句柄释放。独立监听线程只在系统事件上等待，
            // 退出时可以确定最后一次等待已经结束，随后再释放单实例占用。
            Thread listener = new(() => WaitForActivation(activate))
            {
                IsBackground = true,
                Name = "DanmakuLite.Activation"
            };
            listener.Start();
            _listener = listener;
        }
    }

    private void WaitForActivation(Action activate)
    {
        while (!_disposed)
        {
            _activate.WaitOne();
            if (!_disposed)
            {
                // 两个客户端都只向 UI 线程投递请求，避免在这里等待窗口操作完成。
                activate();
            }
        }
    }

    public void Dispose()
    {
        Thread? listener;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            listener = _listener;
        }

        if (listener != null && listener != Thread.CurrentThread)
        {
            _activate.Set();
            listener.Join();
        }
        _activate.Dispose();
    }
}
