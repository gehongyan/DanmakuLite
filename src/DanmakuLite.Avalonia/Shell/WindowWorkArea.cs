using DanmakuLite.Interop;

namespace DanmakuLite.Desktop.Shell;

// 系统拖动结束后再约束到目标屏幕，避免跨屏途中不断拉回原位。
internal sealed class WindowWorkArea
{
    private readonly Window _window;
    private readonly Action? _settled;
    private bool _moving;
    private bool _pending;
    private bool _closed;

    internal bool Adjusting => _moving || _pending;
    internal bool IsSizing { get; private set; }

    internal WindowWorkArea(Window window, Action? settled = null)
    {
        _window = window;
        _settled = settled;
        window.Opened += (_, _) => Check();
        window.Closed += (_, _) =>
        {
            _closed = true;
            Win32Properties.RemoveWndProcHookCallback(window, WindowProc);
        };
        Win32Properties.AddWndProcHookCallback(window, WindowProc);
    }

    private nint WindowProc(nint handle, uint message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case NativeMethods.WmEnterSizeMove:
                _moving = true;
                break;
            case NativeMethods.WmSizing:
                IsSizing = true;
                break;
            case NativeMethods.WmExitSizeMove:
                _moving = false;
                IsSizing = false;
                Check();
                break;
            case NativeMethods.WmDisplayChange:
            case NativeMethods.WmSettingChange:
            case NativeMethods.WmDpiChanged:
                Check();
                break;
        }
        return 0;
    }

    internal void Check()
    {
        if (Adjusting || _closed || _window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" })
        {
            return;
        }
        _pending = true;
        Dispatcher.UIThread.Post(Constrain, DispatcherPriority.Loaded);
    }

    private void Constrain()
    {
        try
        {
            if (_closed || _moving || !_window.IsVisible || _window.WindowState != WindowState.Normal
                || _window.TryGetPlatformHandle() is not { Handle: var hwnd } || hwnd == 0)
            {
                return;
            }

            var screen = _window.Screens.ScreenFromWindow(_window) ?? _window.Screens.Primary;
            if (screen != null)
            {
                PixelRect work = screen.WorkingArea;
                WindowRect.KeepOnScreen(hwnd, new System.Drawing.Rectangle(work.X, work.Y, work.Width, work.Height));
            }
        }
        finally
        {
            _pending = false;
        }
        _settled?.Invoke();
    }
}
