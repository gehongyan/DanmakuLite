using System.Diagnostics;

namespace DanmakuLite.Services.Diagnostics;

// 界面帧订阅本身会驱动重绘。只在消息区有排版、绘制和紧随其后的滚动动效时请求帧。
internal sealed class FrameCounter
{
    private static readonly TimeSpan Idle = TimeSpan.FromMilliseconds(250);
    private long _lastActivity;
    private long _count;

    internal event Action<bool>? Changed;
    internal bool Active { get; private set; }
    internal long Count => Volatile.Read(ref _count);

    internal void Activity(long timestamp)
    {
        _lastActivity = timestamp;
        if (!Active)
        {
            Active = true;
            Changed?.Invoke(true);
        }
    }

    internal void Tick(long timestamp)
    {
        if (!Active)
        {
            return;
        }

        if (Stopwatch.GetElapsedTime(_lastActivity, timestamp) >= Idle)
        {
            Stop();
            return;
        }

        Interlocked.Increment(ref _count);
    }

    internal void Stop()
    {
        if (Active)
        {
            Active = false;
            Changed?.Invoke(false);
        }
    }
}
