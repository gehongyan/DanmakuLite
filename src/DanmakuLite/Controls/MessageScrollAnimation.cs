using System.Diagnostics;
using System.Windows.Threading;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

// 逻辑滚动仍然一次到底。用上一条末行排版前后的实际位置差做一次视觉过渡。
internal sealed class MessageScrollAnimation(MessageStackPanel panel)
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(90);
    private static readonly TimeSpan Cooldown = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan LayoutBudget = TimeSpan.FromMilliseconds(32);
    private readonly TranslateTransform _offset = new();
    private DispatcherTimer? _timer;
    private ListBoxItem? _anchor;
    private ChatLine? _previous;
    private double _bottom;
    private double _distancePixels;
    private double _scale;
    private long _started;
    private long _busy;

    private double MaximumDistance => Math.Min(80, panel.ViewportHeight / 3);

    internal void Prepare(ListBox list, ChatLine previous)
    {
        // 最后一帧可能晚于下一批到达。只在动画确实还没走完时触发降级。
        bool interrupted = _anchor != null
            || (_timer?.IsEnabled == true && Stopwatch.GetElapsedTime(_started) < Duration);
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

        _anchor = anchor;
        _previous = previous;
        _bottom = VisualTreeHelper.GetOffset(anchor).Y + anchor.ActualHeight;
        _started = now;
    }

    // 排版可能多次回收行。位移尚未确定时保留顶部的一小段，开始播放后按实际位置回收。
    internal bool ShouldRetain(UIElement row)
    {
        if (_anchor == null && _timer?.IsEnabled != true)
        {
            return false;
        }
        double top = VisualTreeHelper.GetOffset(row).Y;
        double extra = _anchor == null ? _offset.Y : MaximumDistance;
        return top < panel.ViewportHeight && top + row.RenderSize.Height + extra > 0;
    }

    // 已淘汰的行可能在本次测量前就被回收。只移动实际生成的部分，避免顶部露白。
    private double LimitToRealizedRows(double distance)
    {
        double top = 0;
        for (int i = VisualTreeHelper.GetChildrenCount(panel) - 1; i >= 0; i--)
        {
            if (VisualTreeHelper.GetChild(panel, i) is ListBoxItem { IsVisible: true } row)
            {
                double y = VisualTreeHelper.GetOffset(row).Y;
                if (y < top && y + row.RenderSize.Height >= top - 0.5)
                {
                    top = y;
                }
                if (-top >= distance)
                {
                    return distance;
                }
            }
        }
        return -top;
    }

    internal void AfterLayout()
    {
        if (_anchor is not { } anchor)
        {
            if (_timer?.IsEnabled == true)
            {
                // 换行和回收期间还会发生二次排列，此时可用的顶部空间可能再次减少。
                double available = LimitToRealizedRows(_offset.Y);
                if (available < _offset.Y)
                {
                    _offset.Y = Math.Floor(available * _scale) / _scale;
                }
            }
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
        double distance = LimitToRealizedRows(Math.Min(delta, MaximumDistance));
        if (distance < 1)
        {
            return;
        }

        // 每栏只在播放期间调度。输入优先，忙时按已过时间跳帧，避免积累延迟。
        if (_timer == null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(15)
            };
            _timer.Tick += Step;
            panel.RenderTransform = _offset;
        }
        _started = Stopwatch.GetTimestamp();
        _scale = VisualTreeHelper.GetDpi(panel).DpiScaleY;
        _distancePixels = distance * _scale;
        _offset.Y = Math.Round(_distancePixels) / _scale;
        _timer.Start();
    }

    private void Step(object? sender, EventArgs e)
    {
        // 二次缓出，位移对齐到物理像素，避免文字在运动中落在半像素上。
        double remaining = 1 - Stopwatch.GetElapsedTime(_started) / Duration;
        double pixels = remaining > 0 ? Math.Round(_distancePixels * remaining * remaining) : 0;
        if (pixels < 1)
        {
            Cancel();
            return;
        }
        _offset.Y = Math.Min(_offset.Y, pixels / _scale);
    }

    internal void Cancel()
    {
        _anchor = null;
        _previous = null;
        if (_timer?.IsEnabled == true)
        {
            _timer.Stop();
            _offset.Y = 0;
        }
    }
}
