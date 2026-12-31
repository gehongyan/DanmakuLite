namespace DanmakuLite.Services.Diagnostics;

// UI 线程更新同步位置和展示数，后台采样器及 .NET 诊断工具只读取数值。
internal sealed class FeedCounters
{
    private readonly Lock _gate = new();
    private long _previousReceived;
    private long _previousEvicted;
    private long _displayed;
    private long _synchronized;

    internal MessageTimeline Timeline { get; private set; } = new();

    internal void Attach(MessageTimeline timeline)
    {
        lock (_gate)
        {
            if (Timeline == timeline)
            {
                return;
            }

            TimelineActivity previous = Timeline.ReadActivity();
            _previousReceived += previous.Received;
            _previousEvicted += previous.Evicted;
            _synchronized = 0;
            Timeline = timeline;
        }
    }

    internal void Synchronized(long sequence, int displayed)
    {
        Volatile.Write(ref _synchronized, sequence);
        if (displayed != 0)
        {
            Interlocked.Add(ref _displayed, displayed);
        }
    }

    internal FeedTotals Read()
    {
        lock (_gate)
        {
            long synchronized = Volatile.Read(ref _synchronized);
            TimelineActivity current = Timeline.ReadActivity();
            return new FeedTotals(
                _previousReceived + current.Received,
                Volatile.Read(ref _displayed),
                _previousEvicted + current.Evicted,
                Math.Min(current.Count, current.Appended - synchronized),
                current.Count,
                current.Capacity,
                current.ExtraHistory);
        }
    }
}
