using System.Diagnostics;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

// WPF 一次完成真实滚动。以同一行排版前后的位置差衔接画面，滚轮和新消息共用一个位移。
internal sealed class MessageScrollAnimation(MessageStackPanel panel)
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan LayoutBudget = TimeSpan.FromMilliseconds(32);
    private MessageScrollOffset? _offset;
    private ListBoxItem? _anchor;
    private ChatLine? _previous;
    private double _bottom;
    private long _started;
    private long _busy;
    private bool _wheel;

    private double MaximumDistance => Math.Min(_wheel ? 144 : 80, panel.ViewportHeight / 3);
    internal bool IsWheelScrolling => _wheel && (_anchor != null || _offset?.IsRunning == true);

    internal void Prepare(ListBox list, ChatLine previous)
    {
        // 最后一帧可能晚于下一批到达。只在动画确实还没走完时触发降级。
        bool interrupted = _anchor != null || _offset?.IsInProgress == true;
        Cancel();
        int count = list.Items.Count;
        if (count < 2 || ReferenceEquals(list.Items[count - 1], previous))
        {
            return;
        }

        // 最多合并两条新消息。只查倒数第二、三行，刷屏时直接跟随，不启动计时器或排队。
        int index = count - 2;
        if (!ReferenceEquals(list.Items[index], previous))
        {
            index--;
        }
        long now = Stopwatch.GetTimestamp();
        if (interrupted || index < 0 || !ReferenceEquals(list.Items[index], previous))
        {
            _busy = now;
            return;
        }
        if ((_busy != 0 && Stopwatch.GetElapsedTime(_busy, now) < Cooldown)
            || panel.ScrollOwner is not { ScrollableHeight: > 0 } scroll
            || scroll.ScrollableHeight - scroll.VerticalOffset >= 1
            || list.ItemContainerGenerator.ContainerFromIndex(index) is not ListBoxItem anchor
            || !ReferenceEquals(anchor.DataContext, previous))
        {
            return;
        }
        Capture(anchor, previous, 0);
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
        double top = VisualTreeHelper.GetOffset(row).Y;
        if (_anchor != null)
        {
            double extra = MaximumDistance;
            return top < panel.ViewportHeight + (_wheel ? extra : 0) && top + row.RenderSize.Height + extra > 0;
        }
        double y = top + (_offset?.Value ?? 0);
        return y < panel.ViewportHeight && y + row.RenderSize.Height > 0;
    }

    internal void AfterLayout()
    {
        if (_anchor is not { } anchor)
        {
            _offset?.CheckBounds();
            return;
        }
        bool valid = ReferenceEquals(anchor.DataContext, _previous)
            && ReferenceEquals(VisualTreeHelper.GetParent(anchor), panel);
        _anchor = null;
        _previous = null;
        if (!valid || !panel.IsVisible)
        {
            return;
        }
        if (Stopwatch.GetElapsedTime(_started) > LayoutBudget)
        {
            _busy = Stopwatch.GetTimestamp();
            return;
        }

        double delta = _bottom - (VisualTreeHelper.GetOffset(anchor).Y + anchor.ActualHeight);
        double distance = Math.Clamp(delta, _wheel ? -MaximumDistance : 0, MaximumDistance);
        if (Math.Abs(distance) >= 1)
        {
            _offset ??= new MessageScrollOffset(panel);
            _offset.Start(distance);
        }
    }

    internal void Cancel()
    {
        _wheel = false;
        _anchor = null;
        _previous = null;
        _offset?.Stop();
    }
}
