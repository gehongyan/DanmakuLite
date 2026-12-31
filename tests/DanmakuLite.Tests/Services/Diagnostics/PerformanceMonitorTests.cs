using System.Collections.Concurrent;
using System.IO;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.Tests.Services.Diagnostics;

public sealed class PerformanceMonitorTests : IDisposable
{
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task ClosingPanelKeepsRecordingAndExitFlushesTheFinalShortInterval()
    {
        FeedCounters counters = new();
        ConcurrentQueue<Action> callbacks = new();
        using (PerformanceMonitor monitor = new(counters, () => 42, callbacks.Enqueue, _folder, null))
        {
            Assert.False(monitor.Sampling);
            monitor.Observe(true);
            Assert.True(monitor.Sampling);
            Assert.True(callbacks.TryDequeue(out Action? firstProbe));
            monitor.Observe(false);
            Assert.False(monitor.Sampling);
            Assert.False(Directory.Exists(_folder));

            monitor.Observe(true);
            firstProbe();
            monitor.StartRecording();
            monitor.StartRecording();
            monitor.Observe(false);
            Assert.True(monitor.Sampling);
            Assert.True(monitor.Recording);
            counters.Timeline.Accept(new LiveMessage(MessageKind.Chat, "隐私昵称", "私密内容", DateTimeOffset.Now));
            await Task.Delay(5500);
            Assert.Single(callbacks);
            Assert.NotEmpty(monitor.Samples());
            Assert.Contains(monitor.Samples(), row => row.UiDelayMs >= 500);
            monitor.Reset();
            counters.Timeline.Accept(new LiveMessage(MessageKind.Chat, "隐私昵称", "私密内容", DateTimeOffset.Now));
        }
        foreach (Action callback in callbacks)
        {
            callback();
        }
        string file = Assert.Single(Directory.GetFiles(Path.Combine(_folder, "Diagnostics")));
        string[] lines = await File.ReadAllLinesAsync(file);
        Assert.True(lines.Length >= 3);
        Assert.Equal(2, lines.Skip(1).Sum(line => int.Parse(line.Split(',')[2])));
        Assert.DoesNotContain(lines, line => line.Contains("隐私昵称") || line.Contains("私密内容"));
    }

    [Fact]
    public async Task RecordingFailureIsRecoverableWithoutStoppingTheLiveView()
    {
        Directory.CreateDirectory(_folder);
        string blocker = Path.Combine(_folder, "Diagnostics");
        await File.WriteAllTextAsync(blocker, "keep");
        TaskCompletionSource<string> failed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using PerformanceMonitor monitor = new(new(), () => 0, action => action(), _folder, null);
        monitor.Failed += message => failed.TrySetResult(message);
        monitor.Observe(true);
        monitor.StartRecording();
        string reason = await failed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(reason, monitor.Error);
        Assert.True(monitor.Sampling);
        Assert.False(monitor.Recording);
        Assert.Equal("keep", await File.ReadAllTextAsync(blocker));

        File.Delete(blocker);
        monitor.StartRecording();
        await monitor.StopRecordingAsync();
        Assert.Null(monitor.Error);
        Assert.Single(Directory.GetFiles(blocker));
    }

    [Fact]
    public async Task StoppingWhileOpenKeepsSamplingAndAllowsRestart()
    {
        using PerformanceMonitor monitor = new(new(), () => 0, _ => { }, _folder, null);
        monitor.Observe(true);
        monitor.StartRecording();
        await monitor.StopRecordingAsync();
        Assert.True(monitor.Sampling);
        Assert.False(monitor.Recording);
        Assert.False(monitor.Saving);
        Assert.Null(monitor.Error);
        monitor.StartRecording();
        await monitor.StopRecordingAsync();
        monitor.Observe(false);
        Assert.False(monitor.Sampling);
        Assert.Equal(2, Directory.GetFiles(monitor.Folder!).Length);
    }
}
