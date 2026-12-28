using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;
using DanmakuLite.Effects;
using DanmakuLite.Interop;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;
using static DanmakuLite.Interop.NativeMethods;
using FormsScreen = System.Windows.Forms.Screen;

namespace DanmakuLite.Views.Workspace;

internal sealed class FloatingFeedWindow : Window
{
    private const int ScMinimize = 0xF020;
    private readonly Border _frame = new() { CornerRadius = new CornerRadius(12) };
    private readonly DockPanel _foreground = new() { Margin = new Thickness(8, 5, 8, 8) };
    private readonly ResizeViewport _viewport = new();
    private FloatingPane _pane;
    private HwndSource? _source;
    private bool _moving;
    private bool _boundsPending;
    private bool _dockPending;
    private bool _dismissed;

    internal bool IsResizing => _viewport.IsResizing;
    internal event Action? ResizeStarted;
    internal event Action? DockRequested;
    internal event Action<FloatingPane>? BoundsChanged;

    public FloatingFeedWindow(Window owner, FloatingPane pane, FrameworkElement content, string title)
    {
        _pane = pane;
        // 工作台可能在主窗首次显示前恢复，WPF 设置 Owner 时要求它已有原生句柄。
        if (!owner.IsLoaded)
        {
            new WindowInteropHelper(owner).EnsureHandle();
        }

        Owner = owner;
        Title = title;
        ShowInTaskbar = ShowActivated = false;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        MinWidth = 260;
        MinHeight = 120;
        Left = pane.Left;
        Top = pane.Top;
        Width = Math.Clamp(pane.Width, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
        Height = Math.Clamp(pane.Height, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
        SetBinding(TopmostProperty, new Binding(nameof(Topmost)) { Source = owner, Mode = BindingMode.OneWay });
        SetBinding(Motion.ModeProperty, new Binding
        {
            Path = new PropertyPath(Motion.ModeProperty),
            Source = owner,
            Mode = BindingMode.OneWay
        });
        SetResourceReference(ForegroundProperty, "Ink");
        FontFamily = owner.FontFamily;
        FontSize = owner.FontSize;
        UseLayoutRounding = SnapsToDevicePixels = true;
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

        // 与主窗口一样，背景透明时仍保留命中区域，前景效果不参与背景合成。
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        DockPanel header = new()
        { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 3) };
        Button close = new()
        { Content = "收回", ToolTip = "关闭浮窗并停靠回主窗口", MinWidth = 48 };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(new TextBlock
        {
            Text = title,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0)
        });
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed
                || !WindowDrag.CanStart(header, e.OriginalSource as DependencyObject))
            {
                return;
            }

            e.Handled = true;
            DragMove();
        };
        DockPanel.SetDock(header, Dock.Top);
        _foreground.Children.Add(header);
        _viewport.ResizeStarted += () => ResizeStarted?.Invoke();
        _viewport.Child = content;
        _foreground.Children.Add(_viewport);
        _frame.Child = _foreground;
        Content = _frame;
        IsVisibleChanged += (_, _) => QueueBounds();
        LocationChanged += (_, _) => QueueBounds();
        SizeChanged += (_, _) => QueueBounds();
    }

    internal void ApplyAppearance(
        bool light,
        Brush background,
        double foregroundOpacity,
        bool highContrast,
        ThemeColors? colors = null)
    {
        ThemePalette.Apply(this, light, colors);
        _frame.Background = background;
        TextContrastEffect.Apply(_foreground, highContrast, foregroundOpacity, light);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint handle = new WindowInteropHelper(this).Handle;
        _source = HwndSource.FromHwnd(handle);
        _source?.AddHook(WindowProc);
        DesktopIntegration.DisableMaximize(handle);
        KeepOnScreen(handle);
    }

    private nint WindowProc(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case WmNcHitTest when GetWindowRect(hwnd, out WindowRect bounds) != 0:
                handled = true;
                return (int)bounds.HitTest(lParam, VisualTreeHelper.GetDpi(this));
            case WmSysCommand when (int)(wParam & 0xFFF0) is ScMinimize or ScMaximize:
                handled = true;
                break;
            case WmEnterSizeMove:
                _moving = true;
                break;
            case WmSizing:
                _viewport.BeginResize();
                break;
            case WmExitSizeMove:
                _moving = false;
                _viewport.FinishResize();
                QueueBounds();
                break;
            case WmDisplayChange:
            case WmSettingChange:
            case WmDpiChanged:
                QueueBounds();
                break;
        }
        return 0;
    }

    private static void KeepOnScreen(nint handle)
    {
        if (GetWindowRect(handle, out WindowRect rect) == 0)
        {
            return;
        }

        System.Drawing.Rectangle area = FormsScreen.FromHandle(handle).WorkingArea;
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        System.Drawing.Rectangle target = rect.ConstrainTo(area);
        if (target.Left == rect.Left
            && target.Right == rect.Right
            && target.Top == rect.Top
            && target.Bottom == rect.Bottom)
        {
            return;
        }

        SetWindowPos(
            handle,
            0,
            target.X,
            target.Y,
            target.Width,
            target.Height,
            SwpNoActivate | SwpNoZOrder | SwpNoOwnerZOrder);
    }

    private bool CanSaveBounds => !_dismissed && !_moving && IsVisible && WindowState == WindowState.Normal
        && Owner is { IsVisible: true, WindowState: not WindowState.Minimized };

    private void QueueBounds()
    {
        if (_boundsPending || !CanSaveBounds)
        {
            return;
        }

        _boundsPending = true;
        Dispatcher.InvokeAsync(() =>
        {
            _boundsPending = false;
            if (!CanSaveBounds || _source is not { IsDisposed: false })
            {
                return;
            }
            // 先等 WPF 应用新 DPI 和建议位置，再按目标屏幕的物理工作区约束窗口。
            KeepOnScreen(_source.Handle);
            FloatingPane next = _pane with { Left = Left, Top = Top, Width = ActualWidth, Height = ActualHeight };
            if (!next.HasValidBounds() || next == _pane)
            {
                return;
            }

            _pane = next;
            BoundsChanged?.Invoke(next);
        }, DispatcherPriority.Loaded);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_dismissed || Dispatcher.HasShutdownStarted)
        {
            return;
        }

        e.Cancel = true;
        if (_dockPending)
        {
            return;
        }

        _dockPending = true;
        // 停靠会重建面板并调用 Dismiss，必须等当前 Closing 返回。
        Dispatcher.InvokeAsync(() =>
        {
            _dockPending = false;
            if (!_dismissed)
            {
                DockRequested?.Invoke();
            }
        });
    }

    internal void Dismiss()
    {
        if (_dismissed)
        {
            return;
        }

        _dismissed = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _dismissed = true;
        if (_source is { IsDisposed: false })
        {
            _source.RemoveHook(WindowProc);
        }

        _source = null;
        ResizeStarted = null;
        DockRequested = null;
        BoundsChanged = null;
        _viewport.FinishResize();
        _viewport.Child = null;
        _foreground.Children.Clear();
        BindingOperations.ClearBinding(this, TopmostProperty);
        base.OnClosed(e);
    }
}
