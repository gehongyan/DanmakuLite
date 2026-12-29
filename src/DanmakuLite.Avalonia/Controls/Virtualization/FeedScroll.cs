using System.Diagnostics;
using DanmakuLite.Presentation.Virtualization;

namespace DanmakuLite.Desktop.Controls.Virtualization;

// 滚动条与虚拟列表一次到达目标，逐帧只改变面板的渲染平移。固定的 ScrollContentPresenter 负责裁剪。
internal sealed class FeedScroll
{
    private readonly FeedPanel _panel;
    private readonly FeedViewport<Control> _view;
    private readonly ScrollRows _rows;
    private readonly TranslateTransform _offset = new();
    private readonly Action<TimeSpan> _tick;
    private FeedRow<Control>? _anchor;
    private double _bottom;
    private double _distance;
    private long _started;
    private ScrollTransition _transition;
    private TopLevel? _scheduled;

    internal FeedScroll(FeedPanel panel, FeedViewport<Control> view)
    {
        _panel = panel;
        _view = view;
        _rows = new ScrollRows(view);
        _tick = Tick;
    }

    internal double Offset => _offset.Y;
    internal bool Pending => _anchor != null;
    internal bool Active => Pending || Offset != 0;
    internal bool Retains(int index) => _rows.Contains(index);

    internal void PrepareWheel()
    {
        if (Pending)
        {
            return;
        }

        double middle = _panel.Viewport.Height / 2;
        for (int i = _view.First; i < _view.End && i < _view.Count; i++)
        {
            FeedRow<Control> row = _view[i];
            if (row.Container is { } control && control.Bounds.Top <= middle && control.Bounds.Bottom > middle)
            {
                _anchor = row;
                _bottom = control.Bounds.Bottom + Offset;
                _started = Stopwatch.GetTimestamp();
                return;
            }
        }
    }

    internal void Measure()
    {
        if (_anchor is { } anchor)
        {
            if (anchor.Index < 0)
            {
                Stop();
                return;
            }
            double maximum = ScrollTransition.MaximumDistance(_panel.Viewport.Height, wheel: true);
            double delta = _bottom - _rows.BottomOf(anchor.Index);
            _distance = _rows.Reserve(Math.Clamp(delta, -maximum, maximum), _panel.Viewport.Height);
        }
        else if (Offset != 0)
        {
            // 翻译到达或行高变化可能缩小可用范围，重排后只收窄，不反向跳动。
            double available = _rows.Reserve(Offset, _panel.Viewport.Height);
            if (Math.Abs(available) < Math.Abs(Offset))
            {
                _offset.Y = available;
            }
        }
    }

    internal void Arrange(double width)
    {
        _rows.Arrange(width);
        if (!Pending)
        {
            return;
        }
        _anchor = null;
        TimeSpan layout = Stopwatch.GetElapsedTime(_started);
        if (Math.Abs(_distance) < 1 || layout > ScrollTransition.LayoutBudget
            || TopLevel.GetTopLevel(_panel) is not { } root)
        {
            Stop();
            return;
        }

        _transition = new ScrollTransition(_distance, root.RenderScaling, false, 0, layout);
        _started = Stopwatch.GetTimestamp();
        _offset.Y = _transition.Start;
        _panel.ClipToBounds = false;
        _panel.RenderTransform = _offset;
        if (_scheduled != root)
        {
            _scheduled = root;
            root.RequestAnimationFrame(_tick);
        }
    }

    private void Tick(TimeSpan timestamp)
    {
        TopLevel? root = _scheduled;
        _scheduled = null;
        if (root == null || Pending)
        {
            return;
        }
        double next = _transition.At(Stopwatch.GetElapsedTime(_started).TotalMilliseconds);
        if (next == 0 || Offset == 0 || !Motion.Enabled(_panel) || !_panel.IsEffectivelyVisible
            || TopLevel.GetTopLevel(_panel) != root)
        {
            Stop();
            return;
        }
        if (Math.Abs(next) < Math.Abs(Offset))
        {
            _offset.Y = next;
        }
        _scheduled = root;
        root.RequestAnimationFrame(_tick);
    }

    internal void Stop()
    {
        _anchor = null;
        if (_panel.RenderTransform == _offset)
        {
            _offset.Y = 0;
            _panel.ClearValue(Visual.RenderTransformProperty);
            _panel.ClearValue(Visual.ClipToBoundsProperty);
        }
        if (_rows.Any)
        {
            _rows.Clear();
            _panel.InvalidateMeasure();
        }
    }
}
