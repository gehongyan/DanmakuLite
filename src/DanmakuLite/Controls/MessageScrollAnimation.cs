using System.Diagnostics;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

// WPF 一次完成真实滚动。以同一行排版前后的位置差衔接画面，滚轮和新消息共用一个位移。
internal sealed class MessageScrollAnimation(MessageStackPanel panel)
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan LayoutBudget = TimeSpan.FromMilliseconds(72);
    private static readonly TimeSpan ContinuousInterval = TimeSpan.FromMilliseconds(190);
    private MessageScrollOffset? _offset;
    private OutgoingMessageRows? _outgoing;
    private ListBoxItem? _anchor;
    private ChatLine? _previous;
    private double _bottom;
    private long _started;
    private long _busy;
    private long _lastAppend;
    private bool _continuous;
    private bool _wheel;

    private double MaximumDistance => _wheel ? Math.Min(144, panel.ViewportHeight / 3) : panel.ViewportHeight * 1.5;
    internal bool IsWheelScrolling => _wheel && (_anchor != null || _offset?.IsRunning == true);

    internal void Prepare(ListBox list, ChatLine previous)
    {
        double offset = _offset?.Value ?? 0;
        Cancel();
        int count = list.Items.Count;
        if (count < 2 || ReferenceEquals(list.Items[count - 1], previous))
        {
            return;
        }

        long now = Stopwatch.GetTimestamp();
        if ((_busy != 0 && Stopwatch.GetElapsedTime(_busy, now) < Cooldown)
            || panel.ScrollOwner is not { ScrollableHeight: > 0 } scroll
            || scroll.ScrollableHeight - scroll.VerticalOffset >= 1
            || list.ItemContainerGenerator.ContainerFromItem(previous) is not ListBoxItem anchor
            || !ReferenceEquals(anchor.DataContext, previous))
        {
            return;
        }
        bool burst = count >= 3 && !ReferenceEquals(list.Items[count - 2], previous)
            && !ReferenceEquals(list.Items[count - 3], previous);
        _continuous = burst || offset > 0
            || (_lastAppend != 0 && Stopwatch.GetElapsedTime(_lastAppend, now) < ContinuousInterval);
        _lastAppend = now;
        Capture(anchor, previous, offset);
        if (burst)
        {
            _outgoing ??= new OutgoingMessageRows(panel);
            _outgoing.Capture(previous, offset, _bottom);
        }
    }

    internal void PrepareWheel()
    {
        if (_wheel && _anchor != null)
        {
            return;
        }
        // 连续滚动时从画面当前位置出发，居中的行在双向滚动时都不易被回收。
        double offset = _offset?.Value ?? 0;
        Cancel();
        double middle = panel.ViewportHeight / 2;
        int count = VisualTreeHelper.GetChildrenCount(panel);
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(panel, i) is ListBoxItem { DataContext: ChatLine line } row)
            {
                double top = VisualTreeHelper.GetOffset(row).Y;
                if (top <= middle && top + row.ActualHeight > middle)
                {
                    _wheel = true;
                    Capture(row, line, offset);
                    return;
                }
            }
        }
    }

    private void Capture(ListBoxItem row, ChatLine line, double offset)
    {
        _anchor = row;
        _previous = line;
        _bottom = VisualTreeHelper.GetOffset(row).Y + row.ActualHeight + offset;
        _started = Stopwatch.GetTimestamp();
    }

    internal bool ShouldRetain(UIElement row)
    {
        if (_anchor == null && _offset?.IsRunning != true)
        {
            return false;
        }
        if (_outgoing?.Contains(row) == true)
        {
            return true;
        }
        double top = VisualTreeHelper.GetOffset(row).Y;
        if (_anchor != null)
        {
            double extra = _wheel ? MaximumDistance : 80;
            return top < panel.ViewportHeight + (_wheel ? extra : 0) && top + row.RenderSize.Height + extra > 0;
        }
        double y = top + (_offset?.Value ?? 0);
        return y < panel.ViewportHeight && y + row.RenderSize.Height > 0;
    }

    internal void AfterLayout()
    {
        if (_anchor is not { } anchor)
        {
            if (_offset?.IsRunning == true)
            {
                _outgoing?.Arrange();
            }
            _offset?.CheckBounds();
            return;
        }
        bool valid = ReferenceEquals(anchor.DataContext, _previous)
            && ReferenceEquals(VisualTreeHelper.GetParent(anchor), panel);
        _anchor = null;
        _previous = null;
        if (!valid || !panel.IsVisible)
        {
            Cancel();
            return;
        }
        TimeSpan layout = Stopwatch.GetElapsedTime(_started);
        if (layout > LayoutBudget)
        {
            _busy = Stopwatch.GetTimestamp();
            Cancel();
            return;
        }

        double joined = _outgoing?.Arrange() ?? 0;
        double delta = joined > 0 ? joined : _bottom - (VisualTreeHelper.GetOffset(anchor).Y + anchor.ActualHeight);
        double distance = Math.Clamp(delta, _wheel ? -MaximumDistance : 0, MaximumDistance);
        if (Math.Abs(distance) >= 1)
        {
            _offset ??= new MessageScrollOffset(panel, () => _outgoing?.Clear());
            _offset.Start(distance, _continuous, layout);
        }
        if (_offset?.IsRunning != true)
        {
            _outgoing?.Clear();
        }
    }

    internal void Cancel()
    {
        _wheel = false;
        _continuous = false;
        _outgoing?.Clear();
        _anchor = null;
        _previous = null;
        _offset?.Stop();
    }
}
