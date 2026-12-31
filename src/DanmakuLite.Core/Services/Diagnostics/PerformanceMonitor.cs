using System.Diagnostics;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Services.Diagnostics;

// 面板和记录共用同一采样器。窗口命令来自 UI 线程，采样、计时和 CSV 写入互不等待界面刷新。
internal sealed class PerformanceMonitor : IDisposable
{
    internal const int HistorySeconds = 60;
    // 趋势左端也需要此前几秒的数据，否则同一秒的均值会随曲线左移而改变。
    private const int SampleCapacity = HistorySeconds + MessageRateWindow.Maximum - 1;
    private readonly Lock _gate = new();
    private readonly PerformanceFiles? _files;
    private readonly Action<Action> _post;
    private readonly Process _process = Process.GetCurrentProcess();
    private readonly Queue<PerformanceSample> _history = new(SampleCapacity);
    private readonly PerformanceMeter _meter;
    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly TimeSpan _startup;
    private Timer? _timer;
    private CancellationTokenSource? _inspection;
    private PerformanceRecording? _recording;
    private Task<string?>? _saving;
    private PerformanceReading _previous;
    private PerformanceReading _written;
    private long _posted;
    private double _delay;
    private double _recordDelay;
    private int _ticks;
    private int _inspectionTicks;
    private bool _observing;
    private volatile bool _disposed;

    internal PerformanceMonitor(
        FeedCounters feed, Func<long> imageBytes, Action<Action> post, string? dataFolder, ImageDiskCache? disk)
    {
        _post = post;
        _files = dataFolder == null ? null : new PerformanceFiles(dataFolder);
        _meter = new PerformanceMeter(feed, imageBytes, disk);
        _startup = DateTimeOffset.Now - _process.StartTime;
    }

    internal event Action? Updated;
    internal event Action<string>? Failed;

    internal bool CanRecord => _files != null;
    internal bool Recording => _recording != null;
    internal bool Saving => _saving != null;
    internal bool Sampling => _timer != null;
    internal string? Folder => _files?.DirectoryPath;
    internal string? Error { get; private set; }
    internal TimeSpan Uptime => _startup + Stopwatch.GetElapsedTime(_started);

    internal FrameCounter Frames => _meter.Frames;
    internal void Frame() => Frames.Tick(Stopwatch.GetTimestamp());

    internal PerformanceSample[] Samples(bool includeLeadIn = false)
    {
        lock (_gate)
        {
            PerformanceSample[] samples = _history.ToArray();
            return includeLeadIn || samples.Length <= HistorySeconds ? samples : samples[^HistorySeconds..];
        }
    }

    internal void Observe(bool visible)
    {
        if (_disposed || _observing == visible)
        {
            return;
        }

        _observing = visible;
        UpdateSampling();
    }

    internal void Reset()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _history.Clear();
            _previous = PerformanceReading.Capture(_meter, _process);
            _meter.TakeLayout(false);
            _meter.TakeRender(false);
            _delay = 0;
        }
        Updated?.Invoke();
    }

    internal void StartRecording()
    {
        if (_disposed || _files == null || Recording || Saving)
        {
            return;
        }

        PerformanceRecording recording = new(_files);
        lock (_gate)
        {
            Error = null;
            _written = PerformanceReading.Capture(_meter, _process);
            _recordDelay = 0;
            _ticks = 0;
            _recording = recording;
        }
        UpdateSampling();
        _ = WatchAsync(recording);
    }

    private async Task WatchAsync(PerformanceRecording recording)
    {
        string? error = await recording.Completion.ConfigureAwait(false);
        if (error != null && !_disposed)
        {
            _post(() =>
            {
                if (!_disposed && _recording == recording)
                {
                    lock (_gate)
                    {
                        _recording = null;
                        Error = error;
                    }
                    UpdateSampling();
                    Failed?.Invoke(error);
                }
            });
        }
    }

    internal async Task StopRecordingAsync()
    {
        if (_disposed || _recording == null)
        {
            return;
        }

        lock (_gate)
        {
            _saving = FinishRecording(_recording);
        }
        UpdateSampling();
        string? error = await _saving;
        _saving = null;
        if (!_disposed)
        {
            Error = error;
            Updated?.Invoke();
            if (error != null)
            {
                Failed?.Invoke(error);
            }
        }
    }

    private Task<string?> FinishRecording(PerformanceRecording recording)
    {
        PerformanceReading now = PerformanceReading.Capture(_meter, _process);
        if (now.Timestamp > _written.Timestamp)
        {
            AppendRecording(recording, now);
        }
        _recording = null;
        recording.Finish();
        return recording.Completion;
    }

    private void UpdateSampling()
    {
        bool active = _observing || Recording;
        bool changed = Sampling != active;
        long posted = 0;
        lock (_gate)
        {
            _meter.Enable(active, Recording);
            if (changed && active)
            {
                _history.Clear();
                _previous = PerformanceReading.Capture(_meter, _process);
                _delay = 0;
                posted = _posted = Stopwatch.GetTimestamp();
                _inspectionTicks = 0;
                _inspection = new CancellationTokenSource();
                _ = _meter.RefreshDiskAsync(_inspection.Token);
                _timer = new Timer(Tick, _inspection, 1000, 1000);
            }
            else if (changed)
            {
                StopTimer();
            }
        }
        if (posted != 0)
        {
            _post(() => Delivered(posted));
        }
        Updated?.Invoke();
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
        _inspection?.Cancel();
        _inspection?.Dispose();
        _inspection = null;
        _posted = 0;
    }

    private void Tick(object? owner)
    {
        long posted;
        lock (_gate)
        {
            if (_disposed || _inspection == null || owner != _inspection)
            {
                return;
            }

            PerformanceReading now = PerformanceReading.Capture(_meter, _process);
            if (_posted != 0)
            {
                // 界面阻塞时只保留一个探针。即使 UI 线程未返回，后台记录也能看到延迟增长。
                TrackDelay(Stopwatch.GetElapsedTime(_posted, now.Timestamp).TotalMilliseconds);
            }
            PerformanceSample sample = PerformanceSample.Between(_previous, now, _delay,
                _meter.TakeLayout(false), _meter.TakeRender(false));
            _previous = now;
            if (_history.Count >= SampleCapacity)
            {
                _history.Dequeue();
            }
            _history.Enqueue(sample);

            _delay = 0;
            if (_recording != null && ++_ticks % 5 == 0)
            {
                AppendRecording(_recording, now);
            }

            if (++_inspectionTicks % HistorySeconds == 0)
            {
                _ = _meter.RefreshDiskAsync(_inspection.Token);
            }
            if (_posted != 0)
            {
                return;
            }
            posted = _posted = Stopwatch.GetTimestamp();
        }
        _post(() => Delivered(posted));
    }

    private void Delivered(long posted)
    {
        double elapsed = Stopwatch.GetElapsedTime(posted).TotalMilliseconds;
        lock (_gate)
        {
            if (_disposed || _posted != posted)
            {
                return;
            }
            _posted = 0;
            TrackDelay(elapsed);
        }

        _meter.ReportDelay(elapsed);
        if (_observing)
        {
            Updated?.Invoke();
        }
    }

    private void TrackDelay(double elapsed)
    {
        _delay = Math.Max(_delay, elapsed);
        if (_recording != null)
        {
            _recordDelay = Math.Max(_recordDelay, elapsed);
        }
    }

    private void AppendRecording(PerformanceRecording recording, in PerformanceReading now)
    {
        if (_posted != 0)
        {
            TrackDelay(Stopwatch.GetElapsedTime(_posted, now.Timestamp).TotalMilliseconds);
        }
        recording.Append(PerformanceSample.Between(_written, now, _recordDelay,
            _meter.TakeLayout(true), _meter.TakeRender(true)));
        _written = now;
        _recordDelay = 0;
    }

    public void Dispose()
    {
        Task<string?>? pending;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            pending = _recording == null ? _saving : FinishRecording(_recording);
            StopTimer();
        }

        _meter.Dispose();
        _process.Dispose();
        // 只在退出时等待后台文件关闭，写入器不依赖 UI 上下文。
        pending?.GetAwaiter().GetResult();
    }
}
