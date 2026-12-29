using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace DanmakuLite.Desktop.Views.Workspace;

// 拖放跨越不同 DPI 的主窗和浮窗时，先取屏幕像素，再用每个候选窗口的缩放换算落点。
internal sealed class DockGesture(
    Window owner,
    Func<bool> canEdit,
    Func<FeedGroup, FeedGroup, DockPosition, string?> preview,
    Action<FeedGroup, FeedGroup, DockPosition, PixelPoint> commit)
{
    private readonly List<(FeedGroup Groups, DropHint Hint, bool Floating)> _targets = [];
    private PixelPoint _start;
    private IPointer? _pointer;
    private Control? _handle;
    private TopLevel? _root;
    private FeedGroup _source;
    private FeedGroup _target;
    private DockPosition _position;
    private DropHint? _highlight;
    private bool _valid;
    private bool _dragging;

    internal Control Surface(FeedGroup groups, Control content, bool floating)
    {
        DropHint hint = new();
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
                _handle = handle;
                _start = handle.PointToScreen(e.GetPosition(handle));
                _source = group;
                _pointer = e.Pointer;
            }
        }, RoutingStrategies.Tunnel);
        handle.AddHandler(InputElement.PointerMovedEvent, Moved, RoutingStrategies.Tunnel);
        handle.AddHandler(InputElement.PointerReleasedEvent, Released, RoutingStrategies.Tunnel);
        handle.PointerCaptureLost += (_, e) =>
        {
            if (e.Source == handle && _pointer == e.Pointer)
            {
                Reset();
            }
        };
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        if (_pointer != e.Pointer || _handle == null || !e.GetCurrentPoint(_handle).Properties.IsLeftButtonPressed)
        {
            return;
        }

        PixelPoint point = _handle.PointToScreen(e.GetPosition(_handle));
        if (!_dragging)
        {
            double scale = TopLevel.GetTopLevel(_handle)?.RenderScaling ?? 1;
            if (Math.Abs(point.X - _start.X) + Math.Abs(point.Y - _start.Y) < 5 * scale)
            {
                return;
            }
            _dragging = true;
            _handle.Classes.Add("dragging");
            ToolTip.SetIsOpen(_handle, false);
            _root = TopLevel.GetTopLevel(_handle);
            _root?.AddHandler(InputElement.KeyDownEvent, CancelOnEscape, RoutingStrategies.Tunnel);
            e.Pointer.Capture(_handle);
        }
        HitTest(point);
        e.Handled = true;
    }

    private void CancelOnEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            IPointer? pointer = _pointer;
            Reset();
            pointer?.Capture(null);
        }
    }

    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (_pointer != e.Pointer || _handle == null)
        {
            return;
        }
        if (!_dragging)
        {
            Reset();
            return;
        }

        PixelPoint point = _handle.PointToScreen(e.GetPosition(_handle));
        HitTest(point);
        FeedGroup source = _source;
        FeedGroup target = _target;
        DockPosition position = _position;
        bool valid = _valid;
        Reset();
        e.Pointer.Capture(null);
        e.Handled = true;
        if (valid)
        {
            commit(source, target, position, point);
        }
    }

    private void HitTest(PixelPoint point)
    {
        if (!canEdit())
        {
            ShowAtSource("拉大窗口恢复原布局后可拖放", false);
            return;
        }
        // 浮窗可能覆盖主窗。优先查找浮窗中的目标，避免把拖动误投到它后面的面板。
        if (TryHit(point, floating: true) || TryHit(point, floating: false))
        {
            return;
        }

        if (new Rect(owner.Bounds.Size).Contains(owner.PointToClient(point)))
        {
            HideHint();
            return;
        }
        ShowAtSource("松开以浮动", true);
    }

    private void ShowAtSource(string label, bool valid)
    {
        if (_highlight != null && _target == FeedGroup.None && _valid == valid)
        {
            return;
        }

        HideHint();
        _highlight = _targets.FirstOrDefault(item => (item.Groups & _source) == _source).Hint;
        if (_highlight?.Parent is Panel panel)
        {
            _highlight.Show(DockPosition.Center, panel.Bounds.Size, label);
            _valid = valid;
        }
    }

    private bool TryHit(PixelPoint point, bool floating)
    {
        foreach (var (groups, hint, separate) in _targets)
        {
            if (floating != separate || hint.Parent is not Panel panel || !panel.IsEffectivelyVisible
                || !panel.IsAttachedToVisualTree())
            {
                continue;
            }
            Point local = panel.PointToClient(point);
            if (!new Rect(panel.Bounds.Size).Contains(local))
            {
                continue;
            }

            DockPosition position = Position(groups, panel.Bounds.Size, local, floating);
            if (_highlight != hint || _position != position || _target != groups)
            {
                HideHint();
                _highlight = hint;
                _position = position;
                _target = groups;
                if (preview(_source, _target, position) is { } label)
                {
                    hint.Show(position, panel.Bounds.Size, label);
                    _valid = true;
                }
            }
            return true;
        }
        return false;
    }

    private DockPosition Position(FeedGroup groups, Size size, Point point, bool floating)
    {
        if (floating)
        {
            return DockPosition.Center;
        }
        double x = point.X / Math.Max(1, size.Width);
        double y = point.Y / Math.Max(1, size.Height);
        return x < 0.23 ? DockPosition.Left : x > 0.77 ? DockPosition.Right :
            y < 0.25 ? DockPosition.Top : y > 0.75 ? DockPosition.Bottom :
            ((_source | groups) & FeedGroup.Tools) != 0 ? DockPosition.Right : DockPosition.Center;
    }

    private void HideHint()
    {
        if (_highlight != null)
        {
            _highlight.IsVisible = false;
            _highlight = null;
        }
        _target = FeedGroup.None;
        _valid = false;
    }

    private void Reset()
    {
        _root?.RemoveHandler(InputElement.KeyDownEvent, CancelOnEscape);
        _root = null;
        _handle?.Classes.Remove("dragging");
        _handle = null;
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
