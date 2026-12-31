using System.Diagnostics;

namespace DanmakuLite.Services.Diagnostics;

// 一次采集只读取进程、运行时和本地累计计数，不枚举线程、历史记录或文件。
internal readonly record struct PerformanceReading(
    DateTimeOffset Time,
    long Timestamp,
    FeedTotals Feed,
    ImageTotals Images,
    long Frames,
    TimeSpan ProcessorTime,
    long WorkingSet,
    long Heap,
    long Allocated,
    TimeSpan Pauses,
    int Gen0,
    int Gen1,
    int Gen2)
{
    internal static PerformanceReading Capture(PerformanceMeter meter, Process process) =>
        new(DateTimeOffset.UtcNow, Stopwatch.GetTimestamp(), meter.Feed.Read(), meter.Images, meter.Frames.Count,
            process.TotalProcessorTime, Environment.WorkingSet, GC.GetTotalMemory(false),
            GC.GetTotalAllocatedBytes(false), GC.GetTotalPauseDuration(),
            GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
}
