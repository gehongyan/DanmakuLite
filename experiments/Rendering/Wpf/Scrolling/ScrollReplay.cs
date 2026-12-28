using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Effects;

namespace RenderLab.WpfApp.Scrolling;

internal static class ScrollReplay
{
    private const int Interval = MessageListBox.RefreshIntervalMs;

    internal static async Task RunAsync(string[] args)
    {
        bool quick = args.Contains("--quick");
        bool split = args.Contains("--split");
        int rounds = quick ? 1 : 4;
        int batches = quick ? 10 : 50;
        (int Size, int Period)[] loads = split
            ? [(12, Interval), (120, Interval)]
            : [(1, 480), (1, Interval), (2, Interval), (12, Interval), (60, Interval), (120, Interval)];
        ScrollWindow window = new(split);
        try
        {
            window.Show();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Tier = RenderCapability.Tier >> 16,
                Remote = SystemParameters.IsRemoteSession,
                Motion.CanAnimate,
                Scale = VisualTreeHelper.GetDpi(window).DpiScaleY,
                Processors = Environment.ProcessorCount,
                Interval,
                split,
                rounds,
                batches
            }));
            await WarmupAsync(window, quick);

            for (int round = 0; round < rounds; round++)
            {
                foreach ((int size, int period) in loads)
                {
                    bool mixed = split || size == 12;
                    int steps = period == Interval ? batches : batches / 2;
                    LiveMessage[] messages = Messages(size * steps, mixed);
                    for (int run = 0; run < 2; run++)
                    {
                        bool enabled = run != round % 2;
                        window.Reset(messages);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        await Task.Delay(550);
                        window.Inspect();
                        string result = await MeasureAsync(
                            window, messages, round, size, period, steps, mixed, enabled);
                        await Task.Delay(220);
                        var settled = window.Inspect();
                        if (settled.Animated || !settled.AtEnd || settled.Gap)
                        {
                            throw new InvalidOperationException($"回放结束后仍有位移、空隙或未跟到底部，批量 {size}。");
                        }
                        Console.WriteLine(result);
                    }
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task WarmupAsync(ScrollWindow window, bool quick)
    {
        // 预热行模板、可变高度、动画、满列表淘汰和大批量的路径。计时前让后台编译完成。
        foreach (bool mixed in new[] { true, false })
        {
            int count = quick ? 10 : 48;
            int burst = mixed ? 12 : 120;
            LiveMessage[] warmup = Messages((burst + 1) * count, mixed || window.PaneCount > 1);
            window.Reset(warmup);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            for (int i = 0; i < count * 2; i++)
            {
                window.Append(warmup, i < count ? 1 : burst, true);
                await Task.Delay(i < count ? Interval : 24);
            }
            window.Inspect();
        }
        if (!quick)
        {
            await Task.Delay(3000);
        }
    }

    private static LiveMessage[] Messages(int extra, bool mixed)
    {
        LiveMessage[] messages = new LiveMessage[Scenario.Capacity + extra];
        for (int i = 0; i < messages.Length; i++)
        {
            LiveMessage sample = Scenario.Create(i + 1).Message;
            messages[i] = mixed || sample.Kind == MessageKind.Chat ? sample
                : sample with { Kind = MessageKind.Chat, Price = 0, Count = 1, Text = "晚上好，今天也来听歌了" };
        }
        return messages;
    }

    private static async Task<string> MeasureAsync(ScrollWindow window, LiveMessage[] messages, int round, int size,
        int period, int batches, bool mixed, bool enabled)
    {
        using Process process = Process.GetCurrentProcess();
        double[] timings = new double[batches];
        int[] paneAnimations = new int[window.PaneCount];
        List<ScrollAnomaly> anomalies = [];
        int animations = 0, misses = 0, gaps = 0, maxRows = 0;
        using InputDelayProbe probe = new();
        process.Refresh();
        long allocated = GC.GetTotalAllocatedBytes(true);
        int collections = GC.CollectionCount(0);
        TimeSpan cpu = process.TotalProcessorTime;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < batches; i++)
        {
            long tick = Stopwatch.GetTimestamp();
            window.Append(messages, size, enabled);
            await Dispatcher.Yield(DispatcherPriority.Background);
            timings[i] = Math.Round(Stopwatch.GetElapsedTime(tick).TotalMilliseconds, 3);
            var state = window.Inspect(paneAnimations, anomalies);
            animations += state.Animated ? 1 : 0;
            misses += state.AtEnd ? 0 : 1;
            gaps += state.Gap ? 1 : 0;
            maxRows = Math.Max(maxRows, state.Rows);
            double remaining = (i + 1) * period - Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (remaining > 0)
            {
                await Task.Delay((int)Math.Ceiling(remaining));
            }
        }
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        process.Refresh();
        double cpuMs = (process.TotalProcessorTime - cpu).TotalMilliseconds;
        long bytes = GC.GetTotalAllocatedBytes(true) - allocated;
        return JsonSerializer.Serialize(new
        {
            round,
            size,
            period,
            mixed,
            enabled,
            batches,
            elapsed,
            cpuMs,
            bytes,
            animations,
            paneAnimations,
            misses,
            gaps,
            anomalies,
            maxRows,
            gen0 = GC.CollectionCount(0) - collections,
            workingSet = process.WorkingSet64,
            timings,
            input = probe.Samples
        });
    }
}
