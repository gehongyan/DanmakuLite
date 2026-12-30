using System.Security;

namespace DanmakuLite.Updates;

/// <summary>就绪信号不依赖登录和网络。托盘退出请求经 UI 线程正常关闭，以便先保存用户设置。</summary>
internal sealed class UpdateSession : IDisposable
{
    private readonly EventWaitHandle? _exit;
    private readonly RegisteredWaitHandle? _watch;

    internal UpdateSession(Action requestExit)
    {
        try
        {
            _exit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DanmakuLite.RequestExit");
            _watch = ThreadPool.RegisterWaitForSingleObject(_exit,
                (_, _) => requestExit(), null, Timeout.Infinite, executeOnlyOnce: true);
        }
        catch (Exception error) when (Unavailable(error))
        {
            // 用户仍可从托盘自行退出。
        }
    }

    internal static void WindowReady(Action<string> toast)
    {
        string[] args = Environment.GetCommandLineArgs();
        if (args is [_, "--rollback"])
        {
            toast("新版本未能正常启动，已恢复到之前的版本");
        }
        else if (args is [_, "--update-ready", var id] && Guid.TryParseExact(id, "B", out _))
        {
            try
            {
                using EventWaitHandle ready = EventWaitHandle.OpenExisting(@"Local\DanmakuLite.Ready." + id);
                ready.Set();
            }
            catch (Exception error) when (Unavailable(error))
            {
                // 仅向本次安装器创建的就绪事件应答。
            }
        }
    }

    private static bool Unavailable(Exception error) => error is WaitHandleCannotBeOpenedException
        or UnauthorizedAccessException or SecurityException or IOException;

    public void Dispose()
    {
        _watch?.Unregister(null);
        _exit?.Dispose();
    }
}
