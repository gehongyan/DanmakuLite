using Avalonia.Interactivity;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class PanelWindow : Window
{
    private readonly Border _backdrop;
    private readonly ForegroundContrast _foreground;
    private readonly FloatingPane _saved;
    private readonly WindowWorkArea _workArea;
    private bool _retiring;
    private bool _ready;

    internal event Action? DockRequested;
    internal event Action<FloatingPane>? Moved;

    static PanelWindow()
    {
        ShowActivatedProperty.OverrideDefaultValue<PanelWindow>(false);
        ShowInTaskbarProperty.OverrideDefaultValue<PanelWindow>(false);
        CanMaximizeProperty.OverrideDefaultValue<PanelWindow>(false);
        CanMinimizeProperty.OverrideDefaultValue<PanelWindow>(false);
        MinWidthProperty.OverrideDefaultValue<PanelWindow>(260);
        MinHeightProperty.OverrideDefaultValue<PanelWindow>(120);
        TransparencyLevelHintProperty.OverrideDefaultValue<PanelWindow>([WindowTransparencyLevel.Transparent]);
    }

    internal PanelWindow(Window owner, FloatingPane pane, Control surface, string name)
    {
        _saved = pane;
        _workArea = new WindowWorkArea(this, UpdateBounds);
        Title = $"浮幕 · {name}";
        Icon = owner.Icon;
        Width = pane.Width;
        Height = pane.Height;
        // 原生窗口装饰需要属性变更通知。背景透明度单独由 _backdrop 控制。
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        Palette.SetTextRendering(this);
        TextBlock title = Ui.Text(name);
        title.Margin = new Thickness(4, 0, 0, 0);
        title.FontWeight = FontWeight.SemiBold;
        Border drag = new() { Child = title, Background = Brushes.Transparent };
        drag.PointerPressed += MovePressed;
        Button dock = Ui.Button("收回", Close);
        dock.MinWidth = 48;
        Ui.Hint(dock, "关闭浮窗并停靠回主窗口");
        Grid header = Ui.Row("*,Auto", drag, dock);
        header.Margin = new Thickness(0, 0, 0, 3);
        Grid foreground = Ui.Rows("Auto,*", header, surface);
        foreground.Margin = new Thickness(8, 5, 8, 8);
        _foreground = new ForegroundContrast(foreground);
        _backdrop = new Border { Child = _foreground, CornerRadius = new CornerRadius(12), ClipToBounds = true };
        Content = _backdrop;
        _backdrop.AddHandler(PointerMovedEvent, ResizeHover, RoutingStrategies.Tunnel);
        _backdrop.AddHandler(PointerPressedEvent, ResizePressed, RoutingStrategies.Tunnel);
        PointerExited += (_, _) => _backdrop.ClearValue(CursorProperty);
        PixelPoint start = PixelPoint.FromPoint(new Point(pane.Left, pane.Top), owner.RenderScaling);
        if (owner.Screens.ScreenFromPoint(start) is { } screen)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            PixelRect area = screen.WorkingArea;
            Width = Math.Min(Width, area.Width / screen.Scaling);
            Height = Math.Min(Height, area.Height / screen.Scaling);
            Position = WindowPlacement.Constrain(start, area, Width, Height, screen.Scaling);
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        Opened += (_, _) => _ready = true;
        PositionChanged += (_, _) => UpdateBounds();
        SizeChanged += (_, _) => UpdateBounds();
    }

    internal void Apply(AppSettings settings)
    {
        Topmost = settings.OnTop;
        Motion.Configure(this, settings.AnimationMode);
        _backdrop.Background = Palette.Fade(Palette.Current.Surface, (int)Math.Round(settings.Opacity * 2.55));
        _foreground.Apply(settings);
    }

    private void MovePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.Handled && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            BeginMoveDrag(e);
        }
    }

    private WindowEdge? ResizeEdge(PointerEventArgs e) => CanResize && WindowState == WindowState.Normal
        ? WindowGrip.Edge(e.GetPosition(this), Bounds.Size) : null;

    private void ResizeHover(object? sender, PointerEventArgs e)
    {
        Cursor? cursor = WindowGrip.CursorFor(ResizeEdge(e));
        if (!ReferenceEquals(cursor, _backdrop.Cursor))
        {
            _backdrop.Cursor = cursor;
        }
    }

    private void ResizePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && ResizeEdge(e) is { } edge)
        {
            e.Handled = true;
            BeginResizeDrag(edge, e);
        }
    }

    private void UpdateBounds()
    {
        if (!_ready || _retiring || _workArea.Adjusting || !IsVisible || WindowState != WindowState.Normal
            || Bounds.Width < 1)
        {
            return;
        }
        Point location = Position.ToPoint(RenderScaling);
        Moved?.Invoke(_saved with
        {
            Left = location.X,
            Top = location.Y,
            Width = Bounds.Width,
            Height = Bounds.Height
        });
    }

    internal void Retire()
    {
        _retiring = true;
        Close();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_retiring && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (!_retiring)
                {
                    DockRequested?.Invoke();
                }
            });
        }
        base.OnClosing(e);
    }
}
