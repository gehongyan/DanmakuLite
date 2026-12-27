namespace DanmakuLite.Bilibili.Tests;

internal sealed class MessageClock : TimeProvider
{
    private long _ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(_ticks);
    public override long GetTimestamp() => _ticks;
    public void Advance(TimeSpan elapsed) => _ticks += elapsed.Ticks;
}
