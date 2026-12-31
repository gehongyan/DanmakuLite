using System.Globalization;
using System.IO;
using System.Text;

namespace DanmakuLite.Services.Diagnostics;

// 仅导出白名单中的数值与 UTC 时间。不要把房间、账号、路径或任意事件文本加入记录。
internal static class PerformanceCsv
{
    internal const string Header =
        "utc,seconds,received,displayed,received_per_s,displayed_per_s,pending,history,capacity,evicted,"
        + "cpu_pct,working_set_bytes,managed_heap_bytes,allocated_bytes,allocated_bytes_per_s,"
        + "gc_gen0,gc_gen1,gc_gen2,gc_pause_ms,ui_fps,ui_delay_max_ms,"
        + "layout_count,layout_mean_ms,layout_p99_ms,layout_max_ms,"
        + "render_count,render_mean_ms,render_p99_ms,render_max_ms,"
        + "thumbnail_bytes,disk_cache_bytes,disk_hits,disk_reads,history_extra";

    internal static string Format(in PerformanceSample item)
    {
        FeedTotals feed = item.Feed;
        ImageTotals images = item.Images;
        string disk = images.DiskBytes < 0 ? "" : images.DiskBytes.ToString(CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture,
            $"{item.Time.UtcDateTime:O},{item.Seconds:F3},{feed.Received},{feed.Displayed},"
            + $"{item.ReceivedPerSecond:F3},{item.DisplayedPerSecond:F3},{feed.Pending},{feed.History},"
            + $"{feed.Limit},{feed.Evicted},{item.CpuPercent:F3},{item.WorkingSet},{item.Heap},{item.Allocated},"
            + $"{item.AllocatedPerSecond:F1},{item.Gen0},{item.Gen1},{item.Gen2},{item.PauseMs:F3},"
            + $"{item.FramesPerSecond:F2},{item.UiDelayMs:F3},{Format(item.Layout)},{Format(item.Render)},"
            + $"{images.MemoryBytes},{disk},{images.DiskHits},{images.DiskReads},{feed.ExtraHistory}");
    }

    private static string Format(DurationSummary summary) => summary.Count == 0 ? "0,,," :
        string.Create(CultureInfo.InvariantCulture,
            $"{summary.Count},{summary.MeanMs:F4},{summary.P99Ms:F4},{summary.MaximumMs:F4}");

    internal static async Task ExportAsync(Stream output, IEnumerable<PerformanceSample> samples)
    {
        if (output.CanSeek)
        {
            output.SetLength(0);
            output.Position = 0;
        }
        await using StreamWriter writer = new(output, new UTF8Encoding(false), leaveOpen: true);
        await writer.WriteLineAsync(Header).ConfigureAwait(false);
        foreach (PerformanceSample sample in samples)
        {
            await writer.WriteLineAsync(Format(sample)).ConfigureAwait(false);
        }
    }
}
