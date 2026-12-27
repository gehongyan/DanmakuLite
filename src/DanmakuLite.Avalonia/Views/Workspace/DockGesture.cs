using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace DanmakuLite.Desktop.Views.Workspace;

// 只在拖动标题时命中面板。跨窗使用屏幕像素做中转，在每块屏幕按各自的缩放计算落点。
internal sealed class DockGesture(Action<FeedGroup, FeedGroup, DockPosition, PixelPoint> commit)
{
    private readonly List<(FeedGroup Groups, Border Hint, bool Floating)> _targets = [];
    private PixelPoint _start;
    private IPointer? _pointer;
    private FeedGroup _source;
    private FeedGroup _target;
    private DockPosition _position;
    private Border? _highlight;
    private bool _dragging;

    internal Control Surface(FeedGroup groups, Control content, bool floating)
    {
        Border hint = new()
        {
            IsHitTestVisible = false,
            IsVisible = false,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1.5)
        };
        hint.Bind(Border.BackgroundProperty, hint.GetResourceObservable("AccentPanel"));
        hint.Bind(Border.BorderBrushProperty, hint.GetResourceObservable("Mint"));
        _targets.Add((groups, hint, floating));
        return new Panel { Children = { content, hint } };
    }

    internal void Attach(Control handle, FeedGroup group)
    {
        handle.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            {
                Reset();
                _start = handle.PointToScreen(e.GetPosition(handle));
                _source = group;
                _pointer = e.Pointer;
            }
        }, RoutingStrategies.Tunnel);
        handle.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (_pointer != e.Pointer || !e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            {
                return;
            }

            PixelPoint point = handle.PointToScreen(e.GetPosition(handle));
            if (!_dragging)
            {
                if (Math.Abs(point.X - _start.X) + Math.Abs(point.Y - _start.Y) < 8)
                {
                    return;
                }
                _dragging = true;
                e.Pointer.Capture(handle);
            }
            HitTest(point);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        handle.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (_pointer != e.Pointer)
            {
                return;
            }
            if (!_dragging)
            {
                Reset();
                return;
            }
            PixelPoint point = handle.PointToScreen(e.GetPosition(handle));
            HitTest(point);
            FeedGroup source = _source;
            FeedGroup target = _target;
            DockPosition position = _position;
            Reset();
            e.Pointer.Capture(null);
            e.Handled = true;
            commit(source, target, position, point);
        }, RoutingStrategies.Tunnel);
        handle.PointerCaptureLost += (_, e) =>
        {
            if (e.Source == handle && _pointer == e.Pointer)
            {
                Reset();
            }
        };
    }

    private void HitTest(PixelPoint point)
    {
        foreach ((FeedGroup groups, Border hint, bool floating) in _targets)
        {
            if (hint.Parent is not Panel panel || !panel.IsEffectivelyVisible || !panel.IsAttachedToVisualTree())
            {
                continue;
            }
            Point local = panel.PointToClient(point);
            if (!new Rect(panel.Bounds.Size).Contains(local))
            {
                continue;
            }

            double x = local.X / Math.Max(1, panel.Bounds.Width);
            double y = local.Y / Math.Max(1, panel.Bounds.Height);
            DockPosition position = floating ? DockPosition.Center :
                x < .25 ? DockPosition.Left : x > .75 ? DockPosition.Right :
                y < .25 ? DockPosition.Top : y > .75 ? DockPosition.Bottom : DockPosition.Center;
            if (_highlight != hint || _position != position)
            {
                HideHint();
                _highlight = hint;
                _position = position;
                _target = groups;
                double w = panel.Bounds.Width / 2;
                double h = panel.Bounds.Height / 2;
                hint.Margin = position switch
                {
                    DockPosition.Left => new Thickness(0, 0, w, 0),
                    DockPosition.Right => new Thickness(w, 0, 0, 0),
                    DockPosition.Top => new Thickness(0, 0, 0, h),
                    DockPosition.Bottom => new Thickness(0, h, 0, 0),
                    _ => default
                };
                hint.IsVisible = true;
            }
            return;
        }
        HideHint();
    }

    private void HideHint()
    {
        if (_highlight != null)
        {
            _highlight.IsVisible = false;
            _highlight = null;
        }
        _target = FeedGroup.None;
    }

    private void Reset()
    {
        _dragging = false;
        _pointer = null;
        HideHint();
    }

    internal void Clear()
    {
        Reset();
        _targets.Clear();
    }
}
