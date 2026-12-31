using System.Diagnostics.Metrics;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Services.Diagnostics;

// 单实例桌面客户端的 UI 线程绑定。诊断工具可单独订阅，不依赖监视窗口和文件记录。
internal sealed class PerformanceMeter : IDisposable
{
    internal const string Name = "DanmakuLite";
    [ThreadStatic] private static PerformanceMeter? _ui;
    private readonly Meter _meter = new(Name);
    private readonly Func<long> _imageBytes;
    private readonly ImageDiskCache? _disk;
    private readonly DurationStream _layout;
    private readonly DurationStream _render;
    private readonly Histogram<double> _delay;

    internal PerformanceMeter(FeedCounters feed, Func<long> imageBytes, ImageDiskCache? disk)
    {
        Feed = feed;
        _imageBytes = imageBytes;
        _disk = disk;
        _meter.CreateObservableCounter("danmakulite.events.received", () => Feed.Read().Received, "{event}");
        _meter.CreateObservableCounter("danmakulite.messages.displayed", () => Feed.Read().Displayed, "{message}");
        _meter.CreateObservableCounter("danmakulite.history.evicted", () => Feed.Read().Evicted, "{message}");
        _meter.CreateObservableGauge("danmakulite.messages.pending", () => Feed.Read().Pending, "{message}");
        _meter.CreateObservableGauge("danmakulite.history.count", () => Feed.Read().History, "{message}");
        _meter.CreateObservableGauge("danmakulite.history.extra", () => Feed.Read().ExtraHistory, "{message}");
        _meter.CreateObservableGauge("danmakulite.history.capacity", () => Feed.Read().Limit, "{message}");
        _meter.CreateObservableGauge("danmakulite.images.memory", _imageBytes, "By");
        if (disk != null)
        {
            _meter.CreateObservableCounter("danmakulite.images.disk.hits", () => disk.Hits, "{hit}");
            _meter.CreateObservableCounter("danmakulite.images.disk.reads", () => disk.Reads, "{lookup}");
            _meter.CreateObservableGauge("danmakulite.images.disk.size", () => disk.LastSize, "By");
        }

        _meter.CreateObservableCounter("danmakulite.ui.frames", () => Frames.Count, "{frame}");
        _layout = new(_meter.CreateHistogram<double>("danmakulite.layout.duration", "ms"), Frames.Activity);
        _render = new(_meter.CreateHistogram<double>("danmakulite.render.duration", "ms"), Frames.Activity);
        _delay = _meter.CreateHistogram<double>("danmakulite.ui.delay", "ms");
        _ui = this;
    }

    internal FeedCounters Feed { get; }
    internal FrameCounter Frames { get; } = new();
    internal void ReportDelay(double milliseconds) => _delay.Record(milliseconds);
    internal static DurationScope Layout() => _ui?._layout.Begin() ?? default;
    internal static DurationScope Render() => _ui?._render.Begin() ?? default;
    internal DurationSummary TakeLayout(bool recording) => _layout.Take(recording);
    internal DurationSummary TakeRender(bool recording) => _render.Take(recording);

    internal ImageTotals Images
    {
        get
        {
            long hits = _disk?.Hits ?? 0;
            return new ImageTotals(_imageBytes(), _disk?.LastSize ?? -1, hits, hits + (_disk?.Misses ?? 0));
        }
    }

    internal void Enable(bool sampling, bool recording)
    {
        _layout.Enable(sampling, recording);
        _render.Enable(sampling, recording);
        if (!sampling)
        {
            Frames.Stop();
        }
    }

    internal async Task RefreshDiskAsync(CancellationToken token)
    {
        if (_disk is not { NeedsInspection: true })
        {
            return;
        }

        try
        {
            await _disk.GetSizeAsync(token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // 诊断窗口不改变缓存目录不可用时的降级行为。
        }
    }

    public void Dispose()
    {
        if (_ui == this)
        {
            _ui = null;
        }
        Enable(false, false);
        _meter.Dispose();
    }
}
