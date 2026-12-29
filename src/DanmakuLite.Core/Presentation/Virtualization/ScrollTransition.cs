namespace DanmakuLite.Presentation.Virtualization;

// 两端只需提供实际位移、缩放比例和消息刷新周期。按已用时间取样，掉帧不会积压滚动。
internal readonly struct ScrollTransition
{
    internal static readonly TimeSpan Cooldown = TimeSpan.FromMilliseconds(300);
    internal static readonly TimeSpan LayoutBudget = TimeSpan.FromMilliseconds(72);
    internal static readonly TimeSpan ContinuousInterval = TimeSpan.FromMilliseconds(190);

    private readonly double _pixels;
    private readonly double _scale;
    private readonly double _cruiseMs;

    internal ScrollTransition(double distance, double scale, bool continuous, int intervalMs, TimeSpan layout)
    {
        _scale = scale;
        _pixels = Math.Round(distance * scale);
        // 连续追加时扣除这轮的排版时间，避免每批都落后一点。
        _cruiseMs = continuous ? intervalMs - Math.Min(40, layout.TotalMilliseconds) : 0;
    }

    internal static double MaximumDistance(double viewportHeight, bool wheel) =>
        wheel ? Math.Min(144, viewportHeight / 3) : viewportHeight * 1.5;

    internal double Start => _pixels == 0 ? 0 : _pixels / _scale;

    internal double At(double elapsedMs)
    {
        if (_pixels == 0)
        {
            return 0;
        }
        // 每一帧都对齐物理像素，避免运动时的文字虚边。
        return Math.Round(_pixels * Remaining(elapsedMs)) / _scale;
    }

    private double Remaining(double elapsedMs)
    {
        if (_cruiseMs <= 0)
        {
            double fraction = Math.Max(0, 1 - elapsedMs / 90);
            return fraction * fraction;
        }
        // 连续消息先匀速移动，只有下一批迟迟未到时才在末段减速停住。
        const double deceleration = 40;
        double left = Math.Max(0, _cruiseMs + deceleration / 2 - elapsedMs);
        return left >= deceleration ? 1 - elapsedMs / _cruiseMs : left * left / (2 * deceleration * _cruiseMs);
    }
}
