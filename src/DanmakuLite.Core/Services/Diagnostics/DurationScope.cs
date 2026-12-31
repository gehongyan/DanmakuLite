using System.Diagnostics;

namespace DanmakuLite.Services.Diagnostics;

internal readonly struct DurationScope(DurationStream stream) : IDisposable
{
    private readonly long _started = Stopwatch.GetTimestamp();

    public void Dispose() => stream?.End(_started);
}
