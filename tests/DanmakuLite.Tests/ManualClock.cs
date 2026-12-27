namespace DanmakuLite.Tests;

// 与 Environment.TickCount64 使用相同的毫秒单位。
internal sealed class ManualClock(long initialMilliseconds = 0) : TimeProvider
{
    private long _milliseconds = initialMilliseconds;

    public override long TimestampFrequency => 1000;

    public override long GetTimestamp() => Read();

    internal long Read() => Interlocked.Read(ref _milliseconds);

    internal void Advance(long milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        Interlocked.Add(ref _milliseconds, milliseconds);
    }
}
