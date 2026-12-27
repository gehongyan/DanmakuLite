using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DanmakuLite.Desktop;
using DanmakuLite.Desktop.Preview;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;

namespace RenderLab.Client;

// 实际生产窗口。只把房间、榜单、语音及账号换为内存数据。测试进程不读用户配置，也不接入托盘。
internal sealed class ClientRun(string target)
{
    private readonly MainWindow _window = new(demo: true, play: false)
    {
        ShowInTaskbar = false,
        ShowActivated = false,
        WindowStartupLocation = WindowStartupLocation.Manual
    };
    private readonly List<ClientResult> _results = [];
    private int _index = 96;
    private int _prepared;

    private FeedController Feed => _window.Shell.Timeline.Feed;
    private MessagePane Pane => Feed.Panes.Single();

    internal async Task RunAsync(CancellationToken token)
    {
        try
        {
            PixelRect desktop = _window.Screens.All.MinBy(s => s.Bounds.X)?.Bounds
                ?? throw new InvalidOperationException("缺少 Windows 桌面");
            _window.Position = new PixelPoint(desktop.X - 3400, desktop.Y + 20);
            _window.Show();
            await _window.Ready;
            await Settle();
            if (_window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" }
                || _window.Context.Store != null || _window.Context.Client != null)
            {
                throw new InvalidOperationException("该实验只能在 Windows 离线客户端运行");
            }

            Console.WriteLine($"Win32 / {_window.ActualTransparencyLevel} / {_window.RenderScaling:P0}");
            Capture("streamer");
            foreach (MessagePane pane in Feed.Panes)
            {
                pane.Messages.ContainerPrepared += Prepared;
            }
            Append(220);
            await Settle();
            await Measure("split-append", 240, _ => Append(1), token);
            CheckTail();
            _window.Context.Settings.SwitchPreset(DisplayPreset.Viewer);
            _window.Width = 370;
            _window.Height = 496;
            _window.Shell.ApplySettings();
            await Settle();
            Pane.Messages.ContainerPrepared += Prepared;
            Capture("viewer");
            Append(530);
            await Settle();
            await Measure("append", 360, _ => Append(1), token);
            CheckTail();
            await Measure("burst-10", 80, _ => Append(10), token);
            CheckTail();
            Pane.SetPaused(true);
            await Measure("scroll", 300, i =>
            {
                double offset = i % 100 < 50 ? -48 : 48;
                Pane.Viewport.Offset += new Vector(0, offset);
            }, token);
            Pane.Viewport.Offset -= new Vector(0, 360);
            _window.UpdateLayout();
            long saved = FirstVisible();
            Append(50);
            await Settle();
            if (FirstVisible() != saved)
            {
                throw new InvalidOperationException("回看时新消息改变了阅读位置");
            }
            Pane.SetPaused(false);
            await Settle();
            CheckTail();

            FeedGroup[] order = [FeedGroup.Gift, FeedGroup.Chat, FeedGroup.SuperChat, FeedGroup.None];
            await Measure("tabs", 64, i => _window.Shell.Timeline.Workspace.Select(order[i % order.Length]), token);
            await Settle();
            CheckTail();
            await Measure("resize", 120, i =>
            {
                _window.Width = 324 + Math.Abs(i % 60 - 30) * 5;
            }, token);
            await Settle();
            CheckTail();
            _window.Width = 345;
            _window.Context.Settings.Theme = WindowTheme.Light;
            _window.Shell.ApplySettings();
            // 避开主题切换中的按钮背景过渡。截图等待不计入各场景耗时。
            await Task.Delay(150, token);
            await Settle();
            Capture("light");
            await File.WriteAllTextAsync(Path.Combine(target, "results.json"),
                JsonSerializer.Serialize(_results, new JsonSerializerOptions { WriteIndented = true }), token);
        }
        finally
        {
            _window.Close();
        }
    }

    private void Prepared(object? sender, ContainerPreparedEventArgs e) => _prepared++;

    private void Append(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Feed.Timeline.Accept(SampleMessages.At(_index++));
        }
        Feed.Tick();
    }

    private static Task Settle() => Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background)
        .GetTask();

    private async Task Measure(string label, int steps, Action<int> work, CancellationToken token)
    {
        // 记录从投递到完成布局的主线程时间。渲染提交及休眠不计入延迟，不把它解释成显卡帧率。
        using Process process = Process.GetCurrentProcess();
        TimeSpan before = process.TotalProcessorTime;
        double[] times = new double[steps];
        long allocated = 0;
        _prepared = 0;
        for (int i = 0; i < steps; i++)
        {
            token.ThrowIfCancellationRequested();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            work(i);
            _window.UpdateLayout();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
            await Settle();
            if (i % 6 == 5)
            {
                await Task.Delay(8, token);
            }
        }
        process.Refresh();
        Array.Sort(times);
        double Q(double fraction) => Math.Round(times[(int)Math.Ceiling(fraction * steps) - 1], 3);
        int realized = Feed.Panes.Sum(p => p.Messages.GetRealizedContainers().Count());
        ClientResult result = new(label, steps, Q(.5), Q(.95), Q(.99), Q(1), allocated / steps, _prepared, realized,
            (int)(process.TotalProcessorTime - before).TotalMilliseconds, (int)(process.WorkingSet64 / 1048576));
        _results.Add(result);
        Console.WriteLine(JsonSerializer.Serialize(result));
    }

    private void CheckTail()
    {
        foreach (MessagePane pane in Feed.Panes)
        {
            ListBox list = pane.Messages;
            Control? last = list.ContainerFromIndex(list.ItemCount - 1);
            Point? bottom = last?.TranslatePoint(new Point(0, last.Bounds.Height), list);
            if (last == null || !ReferenceEquals(last.DataContext, pane.Feed.Items[^1])
                || bottom == null || Math.Abs(list.Bounds.Height - bottom.Value.Y) > 2
                || list.GetRealizedContainers().Count() > 50)
            {
                throw new InvalidOperationException($"消息列表未正确跟随末行，当前 {list.ItemCount} 条");
            }
        }
    }

    private long FirstVisible() => Pane.Messages.GetRealizedContainers()
        .Select(control => ((ChatLine)control.DataContext!).Sequence).Min();

    private void Capture(string label)
    {
        _window.UpdateLayout();
        double scale = _window.RenderScaling;
        PixelSize size = PixelSize.FromSize(_window.Bounds.Size, scale);
        using RenderTargetBitmap bitmap = new(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(_window);
        bitmap.Save(Path.Combine(target, label + ".png"), new PngBitmapEncoderOptions());
    }
}
