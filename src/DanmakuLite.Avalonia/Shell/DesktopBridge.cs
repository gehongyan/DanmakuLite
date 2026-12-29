using DanmakuLite.Interop;

namespace DanmakuLite.Desktop.Shell;

// 不拥有 HWND。窗口关闭前先移除消息钩子，再释放托盘及注册在该句柄上的快捷键。
internal sealed class DesktopBridge : IDisposable
{
    private readonly Window _window;
    private readonly HotKeyRegistration _hotKey;
    private readonly TrayIcons _icons;
    private readonly TrayIcon _tray;
    private bool _disposed;

    internal DesktopBridge(Window window, nint handle, Action show, Action rooms, Action settings, Action exit)
    {
        Application app = Application.Current ?? throw new InvalidOperationException("应用尚未初始化。");
        _window = window;
        _hotKey = new HotKeyRegistration(handle);
        NativeMenu menu = new();
        menu.Items.Add(new TrayAction("显示窗口", "\uE923", () => Dispatch(show)));
        menu.Items.Add(new TrayAction("切换直播间", "\uE8A9", () => Dispatch(rooms)));
        menu.Items.Add(new TrayAction("设置", "\uE713", () => Dispatch(settings)));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(new TrayAction("退出", "\uE7E8", () => Dispatch(exit)));
        _tray = new TrayIcon
        {
            Icon = window.Icon,
            ToolTipText = "浮幕 · 桌面弹幕姬",
            Menu = menu,
            IsVisible = true
        };
        _tray.Clicked += (_, _) => Dispatch(show);
        // 只有加入应用的 TrayIcons 后，Avalonia 才会创建原生图标。隐藏主窗不移除它。
        if (TrayIcon.GetIcons(app) is { } icons)
        {
            _icons = icons;
            _icons.Add(_tray);
        }
        else
        {
            _icons = [_tray];
            TrayIcon.SetIcons(app, _icons);
        }
        Win32Properties.AddWndProcHookCallback(window, WindowProc);
    }

    internal event Action? HotKeyPressed;
    internal event Action? SystemChanged;

    internal bool TrySetHotKey(string gesture) => _hotKey.TrySet(gesture);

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
        _icons.Remove(_tray);
        _tray.Dispose();
    }
}
