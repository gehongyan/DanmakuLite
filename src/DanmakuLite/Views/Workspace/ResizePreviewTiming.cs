namespace DanmakuLite.Views.Workspace;

// 每个窗口单独估算。新一轮拖动不沿用上次的消息量和排版成本。
internal sealed class ResizePreviewTiming
{
    private const double InitialIntervalMs = 80;
    private const double MinimumIntervalMs = 16;
    private const double MaximumIntervalMs = 200;
    private double _intervalMs = InitialIntervalMs;
    private double _restMs = InitialIntervalMs;

    internal void Reset()
    {
        _intervalMs = InitialIntervalMs;
        _restMs = InitialIntervalMs;
    }

    internal void RecordLayout(TimeSpan elapsed)
    {
        // 目标是让排版占用约三分之一的时间。变慢立即退让，恢复时每轮消化三分之一的差距。
        double cost = elapsed.TotalMilliseconds;
        double target = cost * 3;
        if (target < _intervalMs)
        {
            target = (_intervalMs * 2 + target) / 3;
        }
        _intervalMs = Math.Clamp(target, MinimumIntervalMs, MaximumIntervalMs);

        // 已用掉的排版时间只扣一次。即使单轮耗时超过上限，也给输入留出空档。
        _restMs = Math.Max(_intervalMs - cost, Math.Min(cost, InitialIntervalMs));
    }

    internal TimeSpan DelayAfter(TimeSpan idle) =>
        TimeSpan.FromMilliseconds(Math.Max(0, _restMs - idle.TotalMilliseconds));
}
