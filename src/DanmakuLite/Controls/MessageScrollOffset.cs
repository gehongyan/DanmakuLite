using System.Diagnostics;
using System.Windows.Threading;

namespace DanmakuLite.Controls;

// 移动已排好的行。只在过渡期间调度，按实际用时跳帧，避免暂停或刷屏后积压动画。
internal sealed class MessageScrollOffset
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(90);
    private readonly MessageStackPanel _panel;
    private readonly TranslateTransform _transform = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(15)
    };
    private long _started;
    private double _distance;
    private double _scale;

    internal MessageScrollOffset(MessageStackPanel panel)
    {
        _panel = panel;
        _timer.Tick += Step;
    }

    internal double Value => _transform.Y;
    internal bool IsRunning => _timer.IsEnabled;
    internal bool IsInProgress => IsRunning && Stopwatch.GetElapsedTime(_started) < Duration;

    internal void Start(double distance)
    {
        _scale = VisualTreeHelper.GetDpi(_panel).DpiScaleY;
        _distance = Math.Round(LimitToRealizedRows(distance) * _scale);
        if (_distance == 0)
        {
            return;
        }

        _panel.RenderTransform = _transform;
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
        // 二次缓出，位移对齐到物理像素，避免文字在运动中落在半像素上。
        double remaining = 1 - Stopwatch.GetElapsedTime(_started) / Duration;
        double pixels = remaining > 0 ? Math.Round(Math.Abs(_distance) * remaining * remaining) : 0;
        if (pixels < 1 || Value == 0)
        {
            Stop();
            return;
        }

        _transform.Y = Math.CopySign(Math.Min(Math.Abs(Value), pixels / _scale), _distance);
    }

    internal void Stop()
    {
        if (IsRunning)
        {
            _timer.Stop();
            _transform.Y = 0;
        }
    }
}
