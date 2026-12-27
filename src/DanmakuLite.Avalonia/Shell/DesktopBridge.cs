using DanmakuLite.Interop;

namespace DanmakuLite.Desktop.Shell;

// 不拥有 HWND。窗口关闭前先移除消息钩子，再释放托盘及注册在该句柄上的快捷键。
internal sealed class DesktopBridge : IDisposable
{
    private readonly Window _window;
    private readonly HotKeyRegistration _hotKey;
    private readonly TrayIcon _tray;
    private bool _disposed;

    internal DesktopBridge(Window window, nint handle, Action show, Action rooms, Action settings, Action exit)
    {
        _window = window;
        _hotKey = new HotKeyRegistration(handle);
        NativeMenu menu = new();
        menu.Items.Add(Item("显示窗口", show));
        menu.Items.Add(Item("切换直播间", rooms));
        menu.Items.Add(Item("设置", settings));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(Item("退出浮幕", exit));
        _tray = new TrayIcon
        {
            Icon = window.Icon,
            ToolTipText = "浮幕 · 桌面弹幕姬",
            Menu = menu
        };
        _tray.Clicked += (_, _) => Dispatch(show);
        Win32Properties.AddWndProcHookCallback(window, WindowProc);
        _tray.IsVisible = true;
    }

    internal event Action? HotKeyPressed;
    internal event Action? SystemChanged;

    internal bool TrySetHotKey(string gesture) => _hotKey.TrySet(gesture);

    private NativeMenuItem Item(string title, Action action)
    {
        NativeMenuItem item = new(title);
        item.Click += (_, _) => Dispatch(action);
        return item;
    }

    private void Dispatch(Action action)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed)
            {
                action();
            }
        });
    }

    private nint WindowProc(nint handle, uint message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case NativeMethods.WmHotKey when _hotKey.Id != 0 && wParam == _hotKey.Id:
                handled = true;
                Dispatch(() => HotKeyPressed?.Invoke());
                break;
            case NativeMethods.WmSettingChange:
                Dispatch(() => SystemChanged?.Invoke());
                break;
        }
        return 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Win32Properties.RemoveWndProcHookCallback(_window, WindowProc);
        _hotKey.Dispose();
        _tray.IsVisible = false;
        _tray.Dispose();
    }
}
