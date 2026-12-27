namespace DanmakuLite.Bilibili.Tests;

internal sealed class MessageClock(long initialSeconds = 0) : TimeProvider
{
    private long _ticks = TimeSpan.FromSeconds(initialSeconds).Ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(_ticks);
    public override long GetTimestamp() => _ticks;
    public void Advance(TimeSpan elapsed) => _ticks += elapsed.Ticks;
}
