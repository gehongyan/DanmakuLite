using System.Diagnostics;
using System.Windows.Threading;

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
    private double _distance;
    private double _scale;
    private double _cruiseMs;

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
        _scale = VisualTreeHelper.GetDpi(_panel).DpiScaleY;
        _distance = Math.Round(LimitToRealizedRows(distance) * _scale);
        if (_distance == 0)
        {
            return;
        }

        _panel.RenderTransform = _transform;
        // 排版耗时也占用了本轮刷新的时间。按剩余时间计算速度，避免连续满屏追加时越落越远。
        _cruiseMs = continuous ? MessageListBox.RefreshIntervalMs - Math.Min(40, layout.TotalMilliseconds) : 0;
        _started = Stopwatch.GetTimestamp();
        _transform.Y = _distance / _scale;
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
            _transform.Y = Math.Truncate(available * _scale) / _scale;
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
        // 位移对齐到物理像素，避免文字在运动中落在半像素上。
        double elapsed = Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
        double remaining = Remaining(elapsed);
        double pixels = Math.Round(Math.Abs(_distance) * remaining);
        if (pixels < 1 || Value == 0)
        {
            Stop();
            return;
        }

        _transform.Y = Math.CopySign(Math.Min(Math.Abs(Value), pixels / _scale), _distance);
    }

    private double Remaining(double elapsed)
    {
        if (_cruiseMs == 0)
        {
            double fraction = Math.Max(0, 1 - elapsed / 90);
            return fraction * fraction;
        }
        // 连续消息先匀速移动，只有下一批迟迟未到时才在末段减速停住。
        const double deceleration = 40;
        double left = Math.Max(0, _cruiseMs + deceleration / 2 - elapsed);
        return left >= deceleration ? 1 - elapsed / _cruiseMs : left * left / (2 * deceleration * _cruiseMs);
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
