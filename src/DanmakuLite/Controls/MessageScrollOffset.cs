using System.Diagnostics;
using System.Windows.Threading;
using DanmakuLite.Presentation.Virtualization;

namespace DanmakuLite.Controls;

// 移动已排好的行。只在过渡期间调度，按实际用时跳帧，避免暂停或刷屏后积压动画。
internal sealed class MessageScrollOffset
{
    private readonly MessageStackPanel _panel;
    private readonly Action _completed;
    private readonly TranslateTransform _transform = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(15)
    };
    private long _started;
    private ScrollTransition _transition;

    internal MessageScrollOffset(MessageStackPanel panel, Action completed)
    {
        _panel = panel;
        _completed = completed;
        _timer.Tick += Step;
    }

    internal double Value => _transform.Y;
    internal bool IsRunning => _timer.IsEnabled;

    internal void Start(double distance, bool continuous, TimeSpan layout)
    {
        double scale = VisualTreeHelper.GetDpi(_panel).DpiScaleY;
        _transition = new ScrollTransition(LimitToRealizedRows(distance), scale,
            continuous, MessageListBox.RefreshIntervalMs, layout);
        if (_transition.Start == 0)
        {
            return;
        }

        _panel.RenderTransform = _transform;
        _started = Stopwatch.GetTimestamp();
        _transform.Y = _transition.Start;
        _timer.Start();
    }

    // 换行和回收期间还会二次排列，可用于过渡的空间可能再次变小。
    internal void CheckBounds()
    {
        if (!IsRunning)
        {
            return;
        }
        double available = LimitToRealizedRows(Value);
        if (Math.Abs(available) < Math.Abs(Value))
        {
            double scale = VisualTreeHelper.GetDpi(_panel).DpiScaleY;
            _transform.Y = Math.Truncate(available * scale) / scale;
        }
    }

    // 向下翻看顶部已生成的行，向上翻则看底部。两边都从视口边界往外查连续的内容。
    private double LimitToRealizedRows(double distance)
    {
        MessageStackPanel panel = _panel;
        bool down = distance > 0;
        double edge = down ? 0 : panel.ViewportHeight;
        double covered = 0;
        int count = VisualTreeHelper.GetChildrenCount(panel);
        for (int i = 0; i < count; i++)
        {
            int index = down ? count - i - 1 : i;
            if (VisualTreeHelper.GetChild(panel, index) is not ListBoxItem { IsVisible: true } row)
            {
                continue;
            }
            double top = VisualTreeHelper.GetOffset(row).Y;
            double bottom = top + row.RenderSize.Height;
            if (top <= edge + 0.5 && bottom >= edge - 0.5)
            {
                edge = down ? top : bottom;
                covered = down ? -edge : edge - panel.ViewportHeight;
                if (covered >= Math.Abs(distance))
                {
                    return distance;
                }
            }
        }
        return Math.CopySign(Math.Max(0, covered), distance);
    }

    private void Step(object? sender, EventArgs e)
    {
        double elapsed = Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
        double next = _transition.At(elapsed);
        if (next == 0 || Value == 0)
        {
            Stop();
            return;
        }

        if (Math.Abs(next) < Math.Abs(Value))
        {
            _transform.Y = next;
        }
    }

    internal void Stop()
    {
        if (IsRunning)
        {
            _timer.Stop();
            _transform.Y = 0;
            _completed();
        }
    }
}
