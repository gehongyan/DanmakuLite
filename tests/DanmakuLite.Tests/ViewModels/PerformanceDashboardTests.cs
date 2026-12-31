using System.IO;
using DanmakuLite.Services.Diagnostics;
using DanmakuLite.ViewModels.Diagnostics;

namespace DanmakuLite.Tests.ViewModels;

public sealed class PerformanceDashboardTests
{
    [Fact]
    public void TrendUsesTheSameScaleForBothLinesAndKeepsMissingTimingsAsGaps()
    {
        MetricTrend trend = new();
        PerformanceSample sample = new()
        {
            Seconds = 2,
            Feed = new FeedTotals(20, 10, 0, 0, 20, 500),
            Layout = new DurationSummary(8, 1, 4, 4),
            WorkingSet = 2 * 1048576,
            Heap = 1048576
        };
        trend.Update([sample], 0);
        Assert.Equal(1, trend.Primary[0]);
        Assert.Equal(0.5, trend.Secondary[0]);
        trend.Update([sample, sample with { Layout = default }], 1);
        Assert.Equal(0.25, trend.Primary[0]);
        Assert.True(double.IsNaN(trend.Primary[1]));
        Assert.True(double.IsNaN(trend.Secondary[1]));
        Assert.Contains("—", trend.First);
        trend.Update([sample], 2);
        Assert.Equal(0.5, trend.Secondary[0]);
        Assert.Contains("MiB", trend.Second);
        trend.Update([], 2);
        Assert.Equal(0, trend.Count);
    }

    [Fact]
    public async Task ExportKeepsTheSnapshotFromBeforeTheFilePickerAndSurvivesWriteFailures()
    {
        using PerformanceMonitor monitor = new(new(), () => 0, action => action(), null, null);
        monitor.Observe(true);
        using PerformanceDashboard dashboard = new(monitor);
        Assert.False(dashboard.CanRecord);
        TaskCompletionSource sampled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        dashboard.Changed += () =>
        {
            if (dashboard.CanExport)
            {
                sampled.TrySetResult();
            }
        };
        await sampled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        monitor.Observe(false);
        await dashboard.ExportAsync(() => throw new IOException());
        Assert.Contains("导出失败", dashboard.Status);
        Assert.True(dashboard.CanExport);

        MemoryStream report = new();
        await dashboard.ExportAsync(() =>
        {
            Assert.False(dashboard.CanExport);
            dashboard.Reset();
            return Task.FromResult<Stream?>(report);
        });
        Assert.False(report.CanWrite);
        Assert.True(report.ToArray().Length > PerformanceCsv.Header.Length);
        Assert.Contains("已导出", dashboard.Status);
        Assert.False(dashboard.CanExport);
    }
}
