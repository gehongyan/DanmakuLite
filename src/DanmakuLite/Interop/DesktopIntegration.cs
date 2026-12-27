using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using static DanmakuLite.Interop.NativeMethods;
using Forms = System.Windows.Forms;

namespace DanmakuLite.Interop;

/// <summary>管理窗口消息钩子、系统托盘与全局热键。</summary>
public sealed class DesktopIntegration : IDisposable
{
    private readonly Window _window;
    private readonly HwndSource _source;
    private readonly Action _toggle;
    private readonly Forms.NotifyIcon _tray;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Icon _icon;
    private int _hotKeyId;
    private HotKeyGesture? _gesture;
    private bool _moving;
    private bool _clampPending;
    private bool _disposed;

    /// <summary>为主窗口注册桌面交互。</summary>
    /// <param name="window">接收系统消息的主窗口。</param>
    /// <param name="toggle">切换窗口可见性的操作。</param>
    /// <param name="show">显示窗口的操作。</param>
    /// <param name="rooms">前往选房页的操作。</param>
    /// <param name="settings">打开设置的操作。</param>
    /// <param name="exit">退出应用的操作。</param>
    /// <exception cref="InvalidOperationException">无法取得窗口句柄。</exception>
    public DesktopIntegration(Window window, Action toggle, Action show, Action rooms, Action settings, Action exit)
    {
        _window = window;
        _toggle = toggle;
        _source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())
            ?? throw new InvalidOperationException("无法取得主窗口句柄。");

        _icon = LoadIcon();
        TrayMenuRenderer renderer = new();
        _menu = new Forms.ContextMenuStrip { Renderer = renderer };
        _menu.Opening += (_, _) => renderer.Apply(_menu, _window);
        _menu.Items.Add("显示窗口", null, (_, _) => Dispatch(show)).Tag = "\uE923";
        _menu.Items.Add("切换直播间", null, (_, _) => Dispatch(rooms)).Tag = "\uE8A9";
        _menu.Items.Add("设置", null, (_, _) => Dispatch(settings)).Tag = "\uE713";
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add("退出", null, (_, _) => Dispatch(exit)).Tag = "\uE7E8";
        _tray = new Forms.NotifyIcon
        {
            Icon = _icon,
            Text = "浮幕 · 桌面弹幕姬",
            ContextMenuStrip = _menu
        };
        _tray.MouseClick += OnTrayClick;
        _source.AddHook(WindowProc);
        DisableMaximize(_source.Handle);
        _window.Closed += OnWindowClosed;
        _tray.Visible = true;
    }

    /// <summary>是否允许通过窗口边缘调整尺寸。</summary>
    public bool ResizeEnabled { get; set; } = true;
    internal bool IsSizing { get; private set; }
    internal bool HorizontalResizeOnly { get; set; }
    internal event Action? SystemSettingsChanged;
    internal event Action? ResizeEdgeHovered;
    internal event Action? Sizing;
    internal event Action? SizingCompleted;

    internal bool IsPointerInside()
    {
        if (_disposed || GetWindowRect(_source.Handle, out WindowRect bounds) == 0)
        {
            return false;
        }

        return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom).Contains(Forms.Cursor.Position);
    }

    /// <summary>注册新的老板键，注册失败时保留已有组合。</summary>
    /// <param name="gesture">热键组合，空字符串表示注销。</param>
    /// <returns>新设置生效时返回 <see langword="true"/>。</returns>
    public bool TrySetHotKey(string gesture)
    {
        if (_disposed)
        {
            return false;
        }

        if (gesture == string.Empty)
        {
            if (_hotKeyId != 0 && UnregisterHotKey(_source.Handle, _hotKeyId) == 0)
            {
                return false;
            }

            _hotKeyId = 0;
            _gesture = null;
            return true;
        }

        if (!HotKeyGesture.TryParse(gesture, out HotKeyGesture next))
        {
            return false;
        }

        if (_gesture == next)
        {
            return true;
        }

        // 两个 ID 轮换，确保新组合已注册成功后才释放旧组合。
        int nextId = _hotKeyId == 1 ? 2 : 1;
        if (RegisterHotKey(_source.Handle, nextId, next.NativeModifiers | ModNoRepeat, next.VirtualKey) == 0)
        {
            return false;
        }

        if (_hotKeyId != 0 && UnregisterHotKey(_source.Handle, _hotKeyId) == 0)
        {
            UnregisterHotKey(_source.Handle, nextId);
            return false;
        }

        _hotKeyId = nextId;
        _gesture = next;
        return true;
    }

    /// <summary>在窗口正常显示且未被拖动时，将窗口位置限制在可用工作区。</summary>
    public void KeepOnScreen()
    {
        if (_disposed || _moving || _window.WindowState != WindowState.Normal)
        {
            return;
        }

        nint handle = _source.Handle;
        if (GetWindowRect(handle, out WindowRect current) == 0)
        {
            return;
        }

        // 在物理像素坐标中计算工作区边界，避免跨屏时混用不同显示器的 DIP。
        Rectangle area = Forms.Screen.FromHandle(handle).WorkingArea;
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        Rectangle target = current.ConstrainTo(area);
        if (target.Left == current.Left && target.Top == current.Top
            && target.Right == current.Right && target.Bottom == current.Bottom)
        {
            return;
        }

        SetWindowPos(handle, 0, target.X, target.Y, target.Width, target.Height,
            SwpNoActivate | SwpNoZOrder | SwpNoOwnerZOrder);
    }

    internal static void DisableMaximize(nint hwnd)
    {
        // 保留 WS_THICKFRAME，继续让系统处理边缘和四角的拖动缩放。
        int style = GetWindowLongW(hwnd, GwlStyle);
        if ((style & WsMaximizeBox) == 0)
        {
            return;
        }

        if (SetWindowLongW(hwnd, GwlStyle, style & ~WsMaximizeBox) == 0)
        {
            return;
        }

        SetWindowPos(hwnd, 0, 0, 0, 0, 0,
            SwpFrameChanged | SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoZOrder | SwpNoOwnerZOrder);
    }

    internal static bool BlockSystemCommand(nint command, bool resizeEnabled) =>
        (command & 0xFFF0) == ScMaximize || (!resizeEnabled && (command & 0xFFF0) == ScSize);

    private nint WindowProc(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case WmHotKey when _hotKeyId != 0 && wParam == _hotKeyId:
                handled = true;
                if (_menu.Visible)
                {
                    _menu.Close();
                }

                Dispatch(_toggle);
                break;
            case WmNcHitTest:
                handled = true;
                if (ResizeEnabled && _window.WindowState == WindowState.Normal
                    && GetWindowRect(hwnd, out WindowRect bounds) != 0)
                {
                    return (int)bounds.HitTest(lParam, VisualTreeHelper.GetDpi(_window), HorizontalResizeOnly);
                }

                return (int)WindowHit.Client;
            case WmStyleChanging when (int)wParam == GwlStyle && lParam != 0:
                // WPF 可能重新写入样式。STYLESTRUCT 的第二个 DWORD 是即将应用的 styleNew。
                int next = Marshal.ReadInt32(lParam, sizeof(int));
                if ((next & WsMaximizeBox) != 0)
                {
                    Marshal.WriteInt32(lParam, sizeof(int), next & ~WsMaximizeBox);
                }

                break;
            case WmSysCommand when BlockSystemCommand(wParam, ResizeEnabled):
                handled = true;
                break;
            case WmNcMouseMove:
                ResizeEdgeHovered?.Invoke();
                break;
            case WmEnterSizeMove:
                _moving = true;
                break;
            case WmSizing:
                IsSizing = true;
                Sizing?.Invoke();
                break;
            case WmExitSizeMove:
                _moving = false;
                if (IsSizing)
                {
                    IsSizing = false;
                    SizingCompleted?.Invoke();
                }

                QueueClamp();
                break;
            case WmSettingChange:
                if (SystemSettingsChanged is { } changed)
                {
                    Dispatch(changed);
                }

                QueueClamp();
                break;
            case WmDisplayChange:
            case WmDpiChanged:
                QueueClamp();
                break;
        }
        return 0;
    }

    private void QueueClamp()
    {
        // 先让 WPF 应用新 DPI 和系统建议的位置，拖动途中不强行拉回原屏。
        if (_moving || _clampPending || _disposed)
        {
            return;
        }

        _clampPending = true;
        _window.Dispatcher.InvokeAsync(() =>
        {
            _clampPending = false;
            KeepOnScreen();
        }, DispatcherPriority.Loaded);
    }

    private void OnTrayClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button == Forms.MouseButtons.Left)
        {
            Dispatch(_toggle);
        }
    }

    private void Dispatch(Action action)
    {
        _window.Dispatcher.InvokeAsync(() =>
        {
            if (!_disposed)
            {
                action();
            }
        }, DispatcherPriority.Send);
    }

    private static Icon LoadIcon()
    {
        try
        {
            if (Environment.ProcessPath is { } path && Icon.ExtractAssociatedIcon(path) is { } icon)
            {
                return icon;
            }
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        {
            // 图标提取失败时，托盘仍须保留恢复窗口的入口。
        }
        return (Icon)SystemIcons.Application.Clone();
    }

    private void OnWindowClosed(object? sender, EventArgs e) => Dispose();

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.Closed -= OnWindowClosed;
        if (!_source.IsDisposed)
        {
            if (_hotKeyId != 0)
            {
                UnregisterHotKey(_source.Handle, _hotKeyId);
            }

            _source.RemoveHook(WindowProc);
        }
        _tray.MouseClick -= OnTrayClick;
        _tray.Visible = false;
        _tray.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
