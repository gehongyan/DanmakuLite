using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace DanmakuLite.Services.Diagnostics;

internal sealed class DurationStream(Histogram<double> instrument, Action<long>? activity = null)
{
    private readonly Lock _gate = new();
    private DurationBuffer? _live;
    private DurationBuffer? _recording;

    internal DurationScope Begin() => _live != null || instrument.Enabled ? new(this) : default;

    internal void End(long start)
    {
        long end = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
        if (instrument.Enabled)
        {
            instrument.Record(elapsed);
        }

        if (_live != null)
        {
            activity?.Invoke(end);
            lock (_gate)
            {
                _live?.Add(elapsed);
                _recording?.Add(elapsed);
            }
        }
    }

    internal void Enable(bool sampling, bool recording)
    {
        lock (_gate)
        {
            _live = sampling ? _live ?? new DurationBuffer() : null;
            _recording = recording ? _recording ?? new DurationBuffer() : null;
        }
    }

    internal DurationSummary Take(bool recording)
    {
        lock (_gate)
        {
            return (recording ? _recording : _live)?.Take() ?? default;
        }
    }
}
