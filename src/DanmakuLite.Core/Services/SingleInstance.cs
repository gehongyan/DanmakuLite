namespace DanmakuLite.Services;

internal sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _activate;
    private RegisteredWaitHandle? _listener;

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
        if (_listener != null)
        {
            throw new InvalidOperationException("已在监听窗口唤回请求。");
        }

        _listener = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) => activate(),
            null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        _listener?.Unregister(null);
        _activate.Dispose();
    }
}
