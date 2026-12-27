namespace DanmakuLite.Tests;

// 与 Environment.TickCount64 使用相同的毫秒单位。
internal sealed class ManualClock(long initialMilliseconds = 0)
{
    private long _milliseconds = initialMilliseconds;

    internal long Read() => Interlocked.Read(ref _milliseconds);

    internal void Advance(long milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        Interlocked.Add(ref _milliseconds, milliseconds);
    }
}
