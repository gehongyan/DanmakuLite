using System.Diagnostics;

namespace DanmakuLite.Services.Diagnostics;

// 时长使用单调时钟。CSV 中时间用于定位，调节系统时间不影响速率。
internal readonly record struct PerformanceSample(
    DateTimeOffset Time,
    double Seconds,
    FeedTotals Feed,
    ImageTotals Images,
    double CpuPercent,
    long WorkingSet,
    long Heap,
    long Allocated,
    int Gen0,
    int Gen1,
    int Gen2,
    double PauseMs,
    long Frames,
    double UiDelayMs,
    DurationSummary Layout,
    DurationSummary Render)
{
    internal double ReceivedPerSecond => Feed.Received / Seconds;
    internal double DisplayedPerSecond => Feed.Displayed / Seconds;
    internal double AllocatedPerSecond => Allocated / Seconds;
    internal double FramesPerSecond => Frames / Seconds;
    internal double? DiskHitRate => Images.DiskReads == 0 ? null : 100d * Images.DiskHits / Images.DiskReads;

    internal static PerformanceSample Between(
        in PerformanceReading before,
        in PerformanceReading now,
        double delayMs,
        DurationSummary layout,
        DurationSummary render)
    {
        double seconds = Math.Max(0.001, Stopwatch.GetElapsedTime(before.Timestamp, now.Timestamp).TotalSeconds);
        double busy = (now.ProcessorTime - before.ProcessorTime).TotalSeconds;
        FeedTotals feed = now.Feed with
        {
            Received = now.Feed.Received - before.Feed.Received,
            Displayed = now.Feed.Displayed - before.Feed.Displayed,
            Evicted = now.Feed.Evicted - before.Feed.Evicted
        };
        ImageTotals images = now.Images with
        {
            DiskReads = now.Images.DiskReads - before.Images.DiskReads,
            DiskHits = now.Images.DiskHits - before.Images.DiskHits
        };
        return new PerformanceSample(
            now.Time, seconds, feed, images, Math.Clamp(100 * busy / seconds / Environment.ProcessorCount, 0, 100),
            now.WorkingSet, now.Heap, now.Allocated - before.Allocated,
            now.Gen0 - before.Gen0, now.Gen1 - before.Gen1, now.Gen2 - before.Gen2,
            (now.Pauses - before.Pauses).TotalMilliseconds, now.Frames - before.Frames, delayMs, layout, render);
    }
}
