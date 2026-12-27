using static DanmakuLite.Interop.NativeMethods;

namespace DanmakuLite.Interop;

// 句柄由界面框架所有。只在窗口所在的线程注册、切换和注销。
internal sealed class HotKeyRegistration(nint handle) : IDisposable
{
    private DesktopShortcut? _gesture;
    private bool _disposed;

    internal int Id { get; private set; }

    internal bool TrySet(string gesture)
    {
        if (_disposed)
        {
            return false;
        }

        if (gesture == string.Empty)
        {
            if (Id != 0 && UnregisterHotKey(handle, Id) == 0)
            {
                return false;
            }

            Id = 0;
            _gesture = null;
            return true;
        }

        if (!DesktopShortcut.TryParse(gesture, out DesktopShortcut next))
        {
            return false;
        }

        if (_gesture == next)
        {
            return true;
        }

        // 两个 ID 轮换，确保新组合已注册成功后才释放旧组合。
        int nextId = Id == 1 ? 2 : 1;
        if (RegisterHotKey(handle, nextId, next.NativeModifiers | ModNoRepeat, next.VirtualKey) == 0)
        {
            return false;
        }

        if (Id != 0 && UnregisterHotKey(handle, Id) == 0)
        {
            UnregisterHotKey(handle, nextId);
            return false;
        }

        Id = nextId;
        _gesture = next;
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (Id != 0)
        {
            UnregisterHotKey(handle, Id);
            Id = 0;
        }
    }
}
