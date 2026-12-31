using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.ViewModels.Diagnostics;

// 展示和导出共享同一批秒级样本，关闭窗口不拥有也不停止记录。
internal sealed class PerformanceDashboard : IDisposable
{
    internal const string Title = "性能与诊断";
    internal const string RecordingHint = "每 5 秒汇总到本机 CSV。关窗后继续记录，退出浮幕自动保存。";
    internal const string ExportHint = "导出最近 60 秒的逐秒统计，不包含消息内容或身份信息。";
    internal const string RateHint = "调整消息曲线和峰值的统计时长。下方明细和导出报告始终按秒显示。";
    private readonly PerformanceMonitor _monitor;
    private readonly AppSettings _settings;
    private readonly Action? _scheduleSave;
    private PerformanceSample[] _samples = [];
    private int _series;
    private string? _status;
    private long _statusSince;
    private bool _saving;
    private bool _disposed;

    internal PerformanceDashboard(PerformanceMonitor monitor, AppSettings? settings = null, Action? scheduleSave = null)
    {
        _monitor = monitor;
        _settings = settings ?? new AppSettings();
        _scheduleSave = scheduleSave;
        _monitor.Updated += Refresh;
        Refresh();
    }

    internal event Action? Changed;
    internal MetricTrend Trend { get; } = new();
    internal bool ShowRateWindow => _series == 0;
    internal int RateSeconds => _settings.MessageRateSeconds;
    internal bool CanRecord => _monitor.CanRecord && !_monitor.Saving;
    internal bool CanExport => _samples.Length != 0 && !_saving;
    internal bool IsRecording => _monitor.Recording;
    internal string RecordLabel => _monitor.Saving ? "保存中…" : IsRecording ? "停止记录" : "开始记录";
    internal string FileName => $"浮幕性能报告-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
    internal string Uptime => $"运行 {(int)_monitor.Uptime.TotalHours:00}:{_monitor.Uptime:mm\\:ss}";
    internal string Status => _monitor.Error ?? (_saving ? "正在导出…" : _status) ??
        (IsRecording ? "正在记录 · 关闭窗口后继续" : _samples.Length == 0 ? "正在采样…" : "每秒刷新 · 仅保留数值");

    internal MetricCell[] Messages { get; } =
    [
        new("即时接收", "上一秒送入时间线的事件，含统计、筛选前与去重前事件。", s => $"{s.ReceivedPerSecond:0.#} 条/s"),
        new("即时展示", "上一秒首次进入可见且未暂停的消息列表，跨面板去重。不代表逐条实际绘制。",
            s => $"{s.DisplayedPerSecond:0.#} 条/s"),
        new("待同步", "最近记录中尚未同步至界面快照的估计条数，不包含主动暂停的等待数。", s => $"{s.Feed.Pending:N0} 条"),
        new("历史", "全房间最近条数 / 上限。加号后为分类和组合另留的去重条数。单独保护的置顶和重要未读另计。", s =>
            s.Feed.ExtraHistory > 0 ? $"{s.Feed.History}/{s.Feed.Limit}  +{s.Feed.ExtraHistory}"
                : $"{s.Feed.History:N0} / {s.Feed.Limit:N0}"),
        new("淘汰", "从「全部」移出的条数。单独分类或组合中可能仍可回看。", s => $"{s.Feed.Evicted / s.Seconds:0.#} 条/s"),
        new("磁盘命中", "图片磁盘读取成功次数占查询次数的比例。没有查询时留空。", s => Percent(s.DiskHitRate))
    ];

    internal MetricCell[] Rendering { get; } =
    [
        new("活跃帧率", "每秒收到的界面帧回调数。消息区静止 250 毫秒后暂停计数，无法反映显示器实际呈现帧率。",
            s => s.Frames == 0 ? "—" : $"{s.FramesPerSecond:0.#} FPS"),
        new("调度延迟", "后台探针排入 UI 线程至处理的最大等待时间，每秒一次。", s => Time(s.UiDelayMs)),
        new("平均排版", "一次消息面板测量的平均耗时。无排版时留空。", s => Duration(s.Layout, false)),
        new("P99 排版", "区间内 99% 的排版耗时不超过此值，最多采最近 4096 次。", s => Duration(s.Layout, true)),
        new("平均绘制", "消息自绘方法的平均耗时，不包含 GPU 合成时间。", s => Duration(s.Render, false)),
        new("P99 绘制", "区间内 99% 的自绘耗时不超过此值，最多采最近 4096 次。", s => Duration(s.Render, true))
    ];

    internal MetricCell[] Resources { get; } =
    [
        new("CPU", "浮幕进程占全部可用逻辑处理器的比例。", s => Percent(s.CpuPercent)),
        new("工作集", "浮幕的物理内存工作集，含原生资源。", s => Bytes(s.WorkingSet)),
        new("托管堆", "当前托管对象大小估计，不主动触发 GC。", s => Bytes(s.Heap)),
        new("分配速率", "每秒新分配的托管内存，不代表净增长。", s => Bytes(s.AllocatedPerSecond) + "/s"),
        new("GC 暂停", "本区间内垃圾回收造成的总暂停时间。", s => Time(s.PauseMs)),
        new("GC 次数", "第 0、1、2 代 GC 的次数。", s => $"{s.Gen0} / {s.Gen1} / {s.Gen2}"),
        new("缩略图", "已解码的静态缩略图及预览缓存估计值，不含动画帧。", s => Bytes(s.Images.MemoryBytes)),
        new("磁盘图片", "共享图片缓存目录的最近一次统计，写入后最多每分钟刷新一次。", s => Bytes(s.Images.DiskBytes))
    ];

    internal void SetSeries(int index)
    {
        _series = index;
        Trend.Update(_samples, _series, RateSeconds);
        Changed?.Invoke();
    }

    internal void SetRateWindow(int seconds)
    {
        if (seconds == RateSeconds || !MessageRateWindow.Choices.Contains(seconds))
        {
            return;
        }
        _settings.MessageRateSeconds = seconds;
        _scheduleSave?.Invoke();
        SetSeries(_series);
    }

    internal void Reset()
    {
        _status = null;
        _monitor.Reset();
    }

    internal async Task ToggleRecordingAsync()
    {
        _status = null;
        if (_monitor.Recording)
        {
            await _monitor.StopRecordingAsync();
            Notify("记录已保存");
            Changed?.Invoke();
        }
        else
        {
            _monitor.StartRecording();
        }
    }

    internal void OpenFolder()
    {
        try
        {
            if (_monitor.Folder is { } folder && Directory.Exists(folder))
            {
                using Process? process = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
                return;
            }
            Notify("开始记录后会创建记录目录");
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            Notify("无法打开记录目录");
        }
        Changed?.Invoke();
    }

    internal async Task ExportAsync(Func<Task<Stream?>> open)
    {
        if (!CanExport)
        {
            return;
        }
        _saving = true;
        Changed?.Invoke();
        PerformanceSample[] report = _samples.Length <= MetricTrend.Capacity
            ? _samples : _samples[^MetricTrend.Capacity..];
        try
        {
            await using Stream? output = await open();
            if (output != null)
            {
                await PerformanceCsv.ExportAsync(output, report);
                Notify($"已导出 {report.Length} 条采样");
            }
        }
        catch (OperationCanceledException)
        {
            // 取消保存仍保留原来的统计和记录状态。
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException
            or InvalidOperationException or ArgumentException or Win32Exception)
        {
            Notify("导出失败，请检查目标目录");
        }
        finally
        {
            _saving = false;
            if (!_disposed)
            {
                Changed?.Invoke();
            }
        }
    }

    private void Notify(string text)
    {
        _status = text;
        _statusSince = Stopwatch.GetTimestamp();
    }

    private void Refresh()
    {
        if (_status != null && Stopwatch.GetElapsedTime(_statusSince) >= TimeSpan.FromSeconds(5))
        {
            _status = null;
        }
        _samples = _monitor.Samples(includeLeadIn: true);
        PerformanceSample? latest = _samples.Length == 0 ? null : _samples[^1];
        foreach (MetricCell cell in Messages)
        {
            cell.Update(latest);
        }
        foreach (MetricCell cell in Rendering)
        {
            cell.Update(latest);
        }
        foreach (MetricCell cell in Resources)
        {
            cell.Update(latest);
        }
        SetSeries(_series);
    }

    private static string Percent(double? value) => value.HasValue ? $"{value.Value:0.##}%" : "—";

    private static string Duration(DurationSummary sample, bool p99) =>
        sample.Count == 0 ? "—" : Time(p99 ? sample.P99Ms : sample.MeanMs);

    private static string Time(double ms) => ms switch
    {
        >= 1000 => $"{ms / 1000:0.00} s",
        > 0 and < 0.1 => $"{ms * 1000:0.#} μs",
        _ => $"{ms:0.00} ms"
    };

    private static string Bytes(double value) => value switch
    {
        < 0 => "—",
        < 1024 => $"{value:0} B",
        < 1048576 => $"{value / 1024:0.#} KiB",
        _ => $"{value / 1048576:0.#} MiB"
    };

    public void Dispose()
    {
        _disposed = true;
        _monitor.Updated -= Refresh;
    }
}
