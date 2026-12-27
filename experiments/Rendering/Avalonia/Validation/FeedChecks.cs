using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Presentation.Virtualization;

namespace RenderLab.AvaloniaApp;

// 独立进程执行完整性检查。截图、遍历容器及断言均不参与计时。
internal sealed class FeedChecks(AvaloniaFeed feed, ListBox list, ObservableCollection<TimelineEntry> items)
{
    private readonly HashSet<Control> _containers = [];

    internal async Task RunAsync(string directory, bool checkReuse)
    {
        Directory.CreateDirectory(directory);
        await feed.LayoutAsync();
        feed.Follow();
        await feed.LayoutAsync();
        await CaptureAsync("initial");

        int before = Prepared();
        for (int i = 0; i < 100; i++)
        {
            feed.Receive(1);
            await feed.LayoutAsync();
            if (checkReuse)
            {
                CheckRows();
                Check(Prepared() == before + i + 1, $"第 {i + 1} 次追加重复准备了容器。");
            }
        }
        await CaptureAsync("single");

        for (int i = 0; i < 40; i++)
        {
            feed.Receive(12);
            await feed.LayoutAsync();
            if (checkReuse)
            {
                CheckRows();
                Check(Prepared() <= before + 100 + (i + 1) * 12, $"第 {i + 1} 次批量追加重复准备了容器。");
            }
        }
        await CaptureAsync("burst");
        feed.Resize(280, 398);
        feed.Follow();
        await feed.LayoutAsync();
        await CaptureAsync("narrow");
        feed.Resize(Scenario.Width, Scenario.Height);
        feed.Follow();
        await feed.LayoutAsync();
        await CaptureAsync("restored");

        if (checkReuse)
        {
            await CheckScrollingAsync();
            await CheckIncomingAsync();
            await CheckPartialCardAsync();
            await CheckCollectionAsync();
        }

        async Task CaptureAsync(string name)
        {
            await Task.Delay(50);
            for (int i = 0; i < 2 && !feed.Inspect().AtEnd; i++)
            {
                feed.Follow();
                await feed.LayoutAsync();
            }
            Check(feed.Inspect().AtEnd, $"{name} 未跟随到末条。");
            feed.Capture(Path.Combine(directory, name + ".png"));
        }
    }

    private async Task CheckScrollingAsync()
    {
        for (int i = 0; i < 100; i++)
        {
            int delta = i < 50 ? -76 : 76;
            Control anchor = MiddleRow();
            double top = Top(anchor);
            object? message = anchor.DataContext;
            feed.Scroll(delta);
            await feed.LayoutAsync();
            CheckRows();
            Check(ReferenceEquals(anchor.DataContext, message), "视口中部的容器被替换。");
            Check(Math.Abs(Top(anchor) - top + delta) <= .5, $"第 {i + 1} 步滚动距离不符。");
        }
        Check(feed.Inspect().AtEnd, "往返滚动后没有回到列表末尾。");

        feed.Scroll(-240);
        await feed.LayoutAsync();
        Control retained = MiddleRow();
        double position = Top(retained);
        object? retainedMessage = retained.DataContext;
        items.RemoveAt(0);
        items.Add(Scenario.Create(2000));
        await feed.LayoutAsync();
        CheckRows();
        Check(ReferenceEquals(retained.DataContext, retainedMessage) && Top(retained) == position,
            "回看时收到新消息导致位置变化。");

        feed.Scroll(-1_000_000);
        await feed.LayoutAsync();
        CheckRows();
        Check(list.ContainerFromIndex(0) is { } first && Top(first) == 0, "无法滚动到第一条。");
        list.ScrollIntoView(231);
        await feed.LayoutAsync();
        CheckRows();
        Check(list.ContainerFromIndex(231) != null, "跨页跳转没有显示目标消息。");
        feed.Follow();
        await feed.LayoutAsync();
        Check(feed.Inspect().AtEnd, "无法恢复自动跟随。");
    }

    private async Task CheckIncomingAsync()
    {
        feed.Scroll(-760);
        await feed.LayoutAsync();
        int next = 2001;
        for (int i = 0; i < 120; i++)
        {
            int delta = (i % 40) switch
            {
                < 10 => -76,
                < 20 => 0,
                < 30 => 76,
                _ => 0
            };
            Control anchor = MiddleRow();
            object? message = anchor.DataContext;
            double top = Top(anchor);
            int prepared = Prepared();
            int count = i % 10 == 9 ? 12 : 1;
            for (int j = 0; j < count; j++)
            {
                items.RemoveAt(0);
                items.Add(Scenario.Create(next++));
            }
            if (delta != 0)
            {
                feed.Scroll(delta);
            }
            await feed.LayoutAsync();
            CheckRows();
            Check(ReferenceEquals(anchor.DataContext, message) && Math.Abs(Top(anchor) - top + delta) <= .5,
                $"第 {i + 1} 次边接收边回看时位置变化。");
            Check(delta != 0 || Prepared() == prepared, "停留回看时重新绑定了可见行。");
        }
        feed.Follow();
        await feed.LayoutAsync();
        Check(feed.Inspect().AtEnd, "连续接收后无法回到最新消息。");
    }

    private async Task CheckPartialCardAsync()
    {
        int index = Enumerable.Range(50, 100).First(i => items[i].Message.Kind == MessageKind.SuperChat);
        list.ScrollIntoView(index);
        await feed.LayoutAsync();
        Control card = list.ContainerFromIndex(index) ?? throw new InvalidOperationException("无法定位 SC。");
        double delta = FeedRow<Control>.EstimatedHeight + 4;
        Check(card.Bounds.Height > delta && Top(card) == 0, "SC 无法作为首行。");
        feed.Scroll(delta);
        await feed.LayoutAsync();
        Check(Top(card) == -delta, "未滚动到 SC 中间。");
        feed.Resize(280, 398);
        await feed.LayoutAsync();
        CheckRows();
        Check(ReferenceEquals(list.ContainerFromIndex(index), card) && Top(card) == -delta,
            "缩窄窗口后跳过了仍可见的 SC。");
        feed.Resize(Scenario.Width, Scenario.Height);
        await feed.LayoutAsync();
        CheckRows();
    }

    private async Task CheckCollectionAsync()
    {
        items.Clear();
        await feed.LayoutAsync();
        Check(!list.GetRealizedContainers().Any(), "清空后仍有容器。");
        items.Add(Scenario.Create(1));
        await feed.LayoutAsync();
        CheckRows();
        Check(list.ContainerFromIndex(0) is { } first && Top(first) == 0, "短列表未从顶部开始。");
        feed.Receive(80);
        await feed.LayoutAsync();
        CheckRows();
        items.Move(items.Count - 1, 0);
        items[^1] = Scenario.Create(3000);
        await feed.LayoutAsync();
        CheckRows();
        Check(feed.Inspect().AtEnd, "替换后未显示最新消息。");
    }

    private void CheckRows()
    {
        Control[] rows = list.GetRealizedContainers().OrderBy(list.IndexFromContainer).ToArray();
        Check(rows.Length is > 0 and < 50, "虚拟化行数超出测试视口范围。");
        _containers.UnionWith(rows);
        Check(_containers.Count < 50, "多次滚动或追加后，使用过的容器数量超出预期。");
        double y = Top(rows[0]);
        Check(y <= .5, "第一条消息上方出现空白。");
        int index = list.IndexFromContainer(rows[0]);
        foreach (Control row in rows)
        {
            Check(ReferenceEquals(list.ContainerFromIndex(index), row)
                && ReferenceEquals(row.DataContext, items[index]), "容器与消息顺序不一致。");
            Check(Math.Abs(y - Top(row)) <= .5 && row.Bounds.Height > 0, "行间存在空隙或重叠。");
            y += row.Bounds.Height;
            index++;
        }
        Check(y >= list.Bounds.Height - .5 || rows.Length == items.Count, "列表底部出现空白。");
    }

    private Control MiddleRow() => list.GetRealizedContainers().First(row =>
        Top(row) <= list.Bounds.Height / 2 && Top(row) + row.Bounds.Height > list.Bounds.Height / 2);

    private double Top(Control control) => control.TranslatePoint(default, list)?.Y
        ?? throw new InvalidOperationException("容器已脱离列表。");

    private int Prepared() => feed.Inspect().Prepared
        ?? throw new InvalidOperationException("缺少 Avalonia 容器统计。");

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
