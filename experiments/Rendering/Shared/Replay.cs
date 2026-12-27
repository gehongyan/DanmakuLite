using System.Diagnostics;
using System.Text.Json;

namespace RenderLab;

/// <summary>控制器与窗口逐阶段握手。屏幕截图独立执行，不计入资源消耗。</summary>
public static class Replay
{
    public static async Task RunAsync<T>(FeedWindow<T> view, string[] args) where T : class
    {
        bool quick = args.Contains("--quick");
        await view.LayoutAsync();
        view.Follow();
        await view.LayoutAsync();
        Write(new { stage = "ready", view.Scale, view.Backend, state = view.Inspect() });

        if (args is [_, "--capture", string path])
        {
            await Task.Delay(350);
            view.Capture(path);
            return;
        }

        if (args.Contains("--probe"))
        {
            return;
        }

        if (args.Contains("--steady") || args.Contains("--compare"))
        {
            await RunSteadyAsync(view);
            if (args.Contains("--compare"))
            {
                await ResizeAsync(view, 96);
            }
            return;
        }

        // 先让模板、字体和渲染管线完成首轮初始化，随后统一热身。
        for (int i = 0; i < 15; i++)
        {
            view.Receive(1);
            await view.LayoutAsync();
            await Task.Delay(25);
        }
        await Task.Delay(300);
        await MeasureAsync("idle", view, quick ? 2 : 20, 100, null);
        await MeasureAsync("chat", view, quick ? 8 : 40, 120, _ => view.Receive(1));
        await MeasureAsync("burst", view, quick ? 8 : 40, 120, _ => view.Receive(12));
        await MeasureAsync("scroll", view, quick ? 12 : 100, 24,
            i => view.Scroll(i < (quick ? 6 : 50) ? -76 : 76));
        await ResizeAsync(view, quick ? 12 : 96);
    }

    private static async Task ResizeAsync<T>(FeedWindow<T> view, int count) where T : class
    {
        view.Follow();
        await view.LayoutAsync();
        await Task.Delay(120);
        await MeasureAsync("resize", view, count, 32, i =>
        {
            int step = Math.Min(i + 1, count - 1 - i);
            view.Resize(Scenario.Width + step * 4, Scenario.Height + step * 2);
            view.Follow();
        });
    }

    private static async Task RunSteadyAsync<T>(FeedWindow<T> view) where T : class
    {
        // 让三种卡片、容器回收和手动滚动都运行过，再开始计时。
        for (int i = 0; i < 80; i++)
        {
            view.Receive(i % 10 == 9 ? 12 : 1);
            await view.LayoutAsync();
            await Task.Delay(80);
        }
        for (int i = 0; i < 20; i++)
        {
            view.Scroll(i < 10 ? -76 : 76);
            await view.LayoutAsync();
            await Task.Delay(24);
        }

        const int growth = 60;
        view.ReserveSpace(growth);
        await view.LayoutAsync();
        view.Follow();
        await view.LayoutAsync();
        await Task.Delay(500);
        await MeasureAsync("idle", view, 25, 100, null);
        await MeasureAsync("grow", view, growth, 120, _ => view.Receive(1));
        await MeasureAsync("chat", view, 100, 120, _ => view.Receive(1));
        await MeasureAsync("burst", view, 40, 120, _ => view.Receive(12));
        await MeasureAsync("scroll", view, 100, 24, i => view.Scroll(i < 50 ? -76 : 76));
    }

    private static void Write(object message) => Console.WriteLine(JsonSerializer.Serialize(message));

    private static async Task MeasureAsync<T>(string stage, FeedWindow<T> view, int count, int period,
        Action<int>? apply) where T : class
    {
        Write(new { stage, signal = "begin" });
        if (Console.ReadLine() != "go")
        {
            throw new EndOfStreamException("需要由 tools/run.py 启动测试。");
        }

        int misses = 0, maxRows = 0, moved = 0, sizeChanges = 0;
        int corrections = 0, sizeErrors = 0;
        double[] times = new double[count];
        ViewState last = view.Inspect();
        ViewState initial = last, middle = last;
        int initialCount = view.Count;
        long allocated = GC.GetTotalAllocatedBytes(true);
        int collections = GC.CollectionCount(0);
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
        {
            long tick = Stopwatch.GetTimestamp();
            if (apply != null)
            {
                apply(i);
                await view.LayoutAsync();
            }

            ViewState state = view.Inspect();
            if (stage is "grow" or "chat" or "burst" or "resize")
            {
                // 可变行高可能使虚拟列表的估算值偏离底部。把补滚成本也算进用时。
                for (int retry = 0; retry < 2 && !state.AtEnd; retry++)
                {
                    corrections++;
                    view.Follow();
                    await view.LayoutAsync();
                    state = view.Inspect();
                }
            }
            times[i] = Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
            if (i + 1 == count / 2)
            {
                middle = state;
            }
            if (stage == "resize")
            {
                int step = Math.Min(i + 1, count - 1 - i);
                if (Math.Abs(state.Width - initial.Width - step * 4) > 0.5
                    || Math.Abs(state.Height - initial.Height - step * 2) > 0.5)
                {
                    sizeErrors++;
                }
            }
            if (stage != "scroll" && !state.AtEnd)
            {
                misses++;
            }

            if (Math.Abs(state.Offset - last.Offset) > 1)
            {
                moved++;
            }
            if (Math.Abs(state.Width - last.Width) > 1)
            {
                sizeChanges++;
            }
            maxRows = Math.Max(maxRows, state.Realized);
            last = state;
            // 固定输入节奏。处理时间超过周期时立即开始下一步，不丢弃输入。
            double remaining = (i + 1) * period - Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (remaining >= 1)
            {
                await Task.Delay((int)remaining);
            }
        }

        await Task.Delay(100);
        ViewState settled = view.Inspect();
        Write(new
        {
            stage,
            signal = "end",
            count,
            period,
            times,
            misses,
            maxRows,
            moved,
            sizeChanges,
            corrections,
            sizeErrors,
            initialCount,
            finalCount = view.Count,
            initial,
            middle,
            paints = settled.Paints - initial.Paints,
            prepared = settled.Prepared - initial.Prepared,
            durationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds,
            allocated = GC.GetTotalAllocatedBytes(true) - allocated,
            collections = GC.CollectionCount(0) - collections,
            state = last
        });
        if (Console.ReadLine() != "next")
        {
            throw new EndOfStreamException();
        }
    }
}
