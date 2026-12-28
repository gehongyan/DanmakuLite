using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MessageScrollTests(WpfTestHost host)
{
    private static MessagePane CreatePane(HwndSource window, int count = 500)
    {
        ChatView view = new();
        MessagePane pane = new(FeedGroup.Messages, (ChatViewModel)view.DataContext, view.PaneHost.Templates, () => { });
        window.RootVisual = pane.Content;
        Add(pane, count, animate: false);
        return pane;
    }

    private static void Add(MessagePane pane, int count, bool animate = true, bool mixed = false)
    {
        var lines = pane.Messages.Snapshot;
        long sequence = lines.Count == 0 ? 0 : lines[^1].Sequence;
        for (int i = 0; i < count; i++)
        {
            sequence++;
            string text = sequence % 5 == 0 ? new string('星', 32) : "晚上好";
            MessageKind kind = (mixed, sequence % 10) switch
            {
                (true, 1) => MessageKind.SuperChat,
                (true, 3 or 7) => MessageKind.Gift,
                _ => MessageKind.Chat
            };
            LiveMessage message = new(kind, "模拟观众", text, DateTimeOffset.UnixEpoch, Price: 30);
            lines.Add(new ChatLine(new TimelineEntry(sequence, message)));
        }
        if (lines.Count > 500)
        {
            lines.RemoveRange(0, lines.Count - 500);
        }

        pane.Update(null, null, false, animate);
        pane.Content.UpdateLayout();
    }

    private static MessageStackPanel Panel(MessagePane pane)
    {
        ListBox list = pane.Feed;
        var container = list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1);
        ListBoxItem tail = Assert.IsType<ListBoxItem>(container);
        Assert.Same(list.Items[^1], tail.DataContext);
        return Assert.IsType<MessageStackPanel>(VisualTreeHelper.GetParent(tail));
    }

    private static HwndSource CreateWindow() => new(new HwndSourceParameters("Follow new messages")
    {
        WindowStyle = 0,
        Width = 364,
        Height = 450
    });

    [Fact]
    public Task FollowingUsesOneVisualSlideAndRetainsThePreviousTopRow() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessagePane pane = CreatePane(window);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Add(pane, 1, animate: false);
        MessageStackPanel panel = Panel(pane);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        object previous = pane.Feed.Items[^1];
        ListBoxItem anchor = Assert.IsType<ListBoxItem>(pane.Feed.ItemContainerGenerator.ContainerFromItem(previous));
        double before = anchor.TranslatePoint(default, pane.Feed).Y;
        Add(pane, 1);
        Assert.Same(previous, pane.Feed.Items[^2]);
        Assert.Same(panel, Panel(pane));
        Assert.InRange(panel.RenderTransform.Value.OffsetY, 1, 80);
        Assert.InRange(Math.Abs(anchor.TranslatePoint(default, pane.Feed).Y - before), 0, 1);
        AssertTopIsCovered(panel, pane.Feed);
        Assert.Equal(new VirtualizationCacheLength(0), VirtualizingPanel.GetCacheLength(pane.Feed));
        Assert.InRange(VisualTreeHelper.GetChildrenCount(panel), 1, 32);
        await Task.Delay(250);
        Assert.True(panel.RenderTransform.Value.IsIdentity);

        Add(pane, 2);
        Assert.InRange(panel.RenderTransform.Value.OffsetY, 1, 80);
        AssertTopIsCovered(panel, pane.Feed);
        pane.Feed.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent
        });
        Assert.True(pane.Paused);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        object paused = pane.Feed.Items[^1];
        Add(pane, 1);
        Assert.Same(paused, pane.Feed.Items[^1]);
        pane.Feed.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent
        });
        Assert.False(pane.Paused);
        Add(pane, 0);
        Assert.NotSame(paused, pane.Feed.Items[^1]);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
    });

    private static void AssertTopIsCovered(MessageStackPanel panel, ListBox list)
    {
        double top = double.MaxValue;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(panel); i++)
        {
            if (VisualTreeHelper.GetChild(panel, i) is ListBoxItem { IsVisible: true } row)
            {
                double y = row.TranslatePoint(default, list).Y;
                if (y + row.ActualHeight > 0)
                {
                    top = Math.Min(top, y);
                }
            }
        }
        Assert.True(top <= 2, $"列表顶部空隙 {top} DIP");
    }

    private static async Task<ChatView> OpenLiveChatAsync(
        HwndSource window, AppSettings settings, MessageTimeline timeline, LiveMessage message)
    {
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        window.RootVisual = view;
        for (int i = 0; i < 60; i++)
        {
            timeline.Accept(message);
        }
        view.Refresh();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        return view;
    }

    [Fact]
    public Task OnlyLiveAppendsCanMoveTheViewAndTheSwitchAppliesImmediately() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessageTimeline timeline = new();
        AppSettings settings = new() { AnimationMode = AnimationMode.Always };
        LiveMessage message = new(MessageKind.Chat, "模拟观众", "晚上好", DateTimeOffset.UnixEpoch);
        ChatView view = await OpenLiveChatAsync(window, settings, timeline, message);
        MessagePane pane = Assert.Single(view.Workspace.Panes);
        MessageStackPanel panel = Panel(pane);
        Assert.True(panel.RenderTransform.Value.IsIdentity);

        timeline.Accept(message);
        view.Refresh();
        view.UpdateLayout();
        Assert.True(panel.RenderTransform.Value.IsIdentity);

        timeline.Accept(message);
        view.Refresh(live: true);
        view.UpdateLayout();
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
        settings.AnimationMode = AnimationMode.Off;
        view.Configure(settings, compact: false);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        timeline.Accept(message);
        view.Refresh(live: true);
        view.UpdateLayout();
        Assert.Equal(63, pane.Feed.Items.Count);
        Assert.True(Panel(pane).RenderTransform.Value.IsIdentity);
    });

    [Fact]
    public Task ResizingStopsTheSlideUntilTheNextLiveAppendAfterRelease() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessageTimeline timeline = new();
        AppSettings settings = new() { AnimationMode = AnimationMode.Always };
        LiveMessage sample = new(MessageKind.Chat, "模拟观众", "晚上好", DateTimeOffset.UnixEpoch);
        ChatView view = await OpenLiveChatAsync(window, settings, timeline, sample);
        MessagePane pane = Assert.Single(view.Workspace.Panes);
        MessageStackPanel panel = Panel(pane);
        void Append()
        {
            timeline.Accept(sample);
            view.Refresh(live: true);
            view.UpdateLayout();
        }

        Append();
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
        view.MessageViewport.BeginResize();
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        Append();
        Assert.Equal(62, pane.Feed.Items.Count);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        view.MessageViewport.FinishResize();
        view.UpdateLayout();
        Append();
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
    });

    [Fact]
    public Task TwoGiftsRetainEnoughRowsAcrossRepeatedLayoutPasses() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = new(new HwndSourceParameters("Gift column")
        {
            WindowStyle = unchecked((int)0x80000000),
            Width = 400,
            Height = 510
        });
        MessagePane pane = CreatePane(window, 0);
        pane.Content.Margin = new Thickness(10, 5, 10, 5);
        var lines = pane.Messages.Snapshot;
        LiveMessage gift = new(MessageKind.Gift, "模拟观众", "花束", DateTimeOffset.UnixEpoch, Price: 8);
        for (int i = 1; i <= 100; i++)
        {
            lines.Add(new ChatLine(new TimelineEntry(i, gift)));
        }
        Add(pane, 0, animate: false);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        lines.RemoveRange(0, 2);
        lines.Add(new ChatLine(new TimelineEntry(101, gift)));
        lines.Add(new ChatLine(new TimelineEntry(102, gift)));
        Add(pane, 0);
        MessageStackPanel panel = Panel(pane);
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
        AssertTopIsCovered(panel, pane.Feed);
        await Dispatcher.Yield(DispatcherPriority.Background);
        AssertTopIsCovered(panel, pane.Feed);
    });

    [Fact]
    public Task ASecondMeasureCanShrinkTheTailWithoutLeavingAnOverscroll() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessagePane pane = CreatePane(window);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        MessageStackPanel panel = Panel(pane);
        Add(pane, 12, mixed: true);
        ListBox list = pane.Feed;
        var container = list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1);
        ListBoxItem last = Assert.IsType<ListBoxItem>(container);
        double height = last.ActualHeight;
        last.Height = height + 19;
        list.UpdateLayout();
        panel.SetVerticalOffset(double.PositiveInfinity);
        list.UpdateLayout();
        Assert.True(last.ActualHeight > height);

        // 模拟卡片在第一次排列后少换一行。此时还没执行下一轮调度器回调。
        last.ClearValue(FrameworkElement.HeightProperty);
        list.UpdateLayout();
        Assert.Equal(height, last.ActualHeight);
        Assert.InRange(Math.Abs(panel.ExtentHeight - panel.ViewportHeight - panel.VerticalOffset), 0, 1);
        double edge = last.TranslatePoint(new Point(0, height), list).Y - panel.RenderTransform.Value.OffsetY;
        Assert.InRange(Math.Abs(edge - list.ActualHeight), 0, 2);
        AssertCovered(panel, list);
    });

    [Theory]
    [InlineData(14)]
    [InlineData(16)]
    public Task VariableHeightBurstsStayAlignedAndKeepHistoryStill(int fontSize) => host.RunTaskAsync(async () =>
    {
        using HwndSource first = CreateWindow();
        using HwndSource second = CreateWindow();
        MessagePane live = CreatePane(first);
        MessagePane history = CreatePane(second, 0);
        history.Feed.FontSize = fontSize;
        Add(history, 500, animate: false);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        history.Paused = true;
        MessageStackPanel pausedPanel = Panel(history);
        pausedPanel.SetVerticalOffset(pausedPanel.VerticalOffset - 130);
        history.Content.UpdateLayout();
        // 可变行高的虚拟列表会在下一轮布局校正手动滚动的位置。等校正结束再记录回看基准。
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        double position = pausedPanel.VerticalOffset;
        object last = history.Feed.Items[^1];
        var anchor = Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(pausedPanel))
            .Select(i => (ListBoxItem)VisualTreeHelper.GetChild(pausedPanel, i))
            .First(row => row.IsVisible && row.TranslatePoint(default, history.Feed).Y >= 0);
        object message = anchor.DataContext;
        double top = anchor.TranslatePoint(default, history.Feed).Y;
        Assert.InRange(top, 0, history.Feed.ActualHeight - 1);

        for (int i = 0; i < 25; i++)
        {
            Add(live, 12, animate: i % 2 == 0, mixed: true);
            Add(history, 12, mixed: true);
            await Dispatcher.Yield(DispatcherPriority.Background);

            MessageStackPanel panel = Panel(live);
            if (i % 2 != 0)
            {
                Assert.True(panel.RenderTransform.Value.IsIdentity);
            }
            AssertTopIsCovered(panel, live.Feed);
            var container = live.Feed.ItemContainerGenerator.ContainerFromIndex(live.Feed.Items.Count - 1);
            ListBoxItem tail = Assert.IsType<ListBoxItem>(container);
            double bottom = tail.TranslatePoint(new Point(0, tail.ActualHeight), live.Feed).Y
                - panel.RenderTransform.Value.OffsetY;
            Assert.InRange(Math.Abs(bottom - live.Feed.ActualHeight), 0, 2);
            Assert.InRange(VisualTreeHelper.GetChildrenCount(panel), 1, 32);
            Assert.Same(last, history.Feed.Items[^1]);
            Assert.Equal(position, pausedPanel.VerticalOffset);
            Assert.Same(message, anchor.DataContext);
            Assert.Equal(top, anchor.TranslatePoint(default, history.Feed).Y);
            Assert.True(pausedPanel.RenderTransform.Value.IsIdentity);
        }
    });

    [Fact]
    public Task DisablingHidingOrResizingImmediatelyStopsTheCurrentSlide() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessagePane pane = CreatePane(window);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        MessageStackPanel panel = Panel(pane);
        Add(pane, 1);
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
        Add(pane, 0, animate: false);
        Assert.True(panel.RenderTransform.Value.IsIdentity);

        Add(pane, 1);
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
        pane.Content.Visibility = Visibility.Hidden;
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        pane.Content.Visibility = Visibility.Visible;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

        Add(pane, 1);
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
        pane.Content.Height = 306;
        pane.Content.UpdateLayout();
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        await Task.Delay(160);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
    });

    [Fact]
    public Task BurstsJoinTwoViewportsWithoutRealizingTheSkippedHistory() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessagePane pane = CreatePane(window);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        MessageStackPanel panel = Panel(pane);
        int slides = 0;
        foreach (int size in new[] { 3, 6, 12, 60, 120, 120, 120, 3, 1 })
        {
            long previous = Assert.IsType<ChatLine>(pane.Feed.Items[^1]).Sequence;
            Add(pane, size);
            Assert.Same(panel, Panel(pane));
            Assert.Equal(previous + size, Assert.IsType<ChatLine>(pane.Feed.Items[^1]).Sequence);
            Assert.Equal(500, pane.Feed.Items.Count);
            Assert.InRange(VisualTreeHelper.GetChildrenCount(panel), 1, 48);
            Assert.InRange(panel.RenderTransform.Value.OffsetY, 0, panel.ViewportHeight * 1.5 + 1);
            AssertCovered(panel, pane.Feed);
            if (size >= 60 && panel.RenderTransform.Value.OffsetY > panel.ViewportHeight * 0.85)
            {
                slides++;
            }
            await Task.Delay(75);
            AssertCovered(panel, pane.Feed);
        }
        Assert.True(slides > 0);
        await Task.Delay(230);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        AssertCovered(panel, pane.Feed);
    });

    private static void AssertCovered(MessageStackPanel panel, ListBox list)
    {
        double bottom = 1;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(panel); i++)
        {
            if (VisualTreeHelper.GetChild(panel, i) is not ListBoxItem { IsVisible: true } row)
            {
                continue;
            }
            double y = row.TranslatePoint(default, list).Y;
            if (y + row.ActualHeight <= 0 || y >= list.ActualHeight)
            {
                continue;
            }
            Assert.True(y <= bottom + 1, $"行间空隙 {y - bottom} DIP");
            bottom = Math.Max(bottom, y + row.ActualHeight);
        }
        Assert.True(bottom >= list.ActualHeight - 2, $"底部空隙 {list.ActualHeight - bottom} DIP");
    }

    [Fact]
    public Task FullScreenBurstKeepsRowsJoinedAndSkippedHistoryRemainsScrollable() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessagePane pane = CreatePane(window);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        MessageStackPanel panel = Panel(pane);
        Add(pane, 120, mixed: true);
        var shift = Assert.IsType<TranslateTransform>(panel.RenderTransform);
        double distance = shift.Y;
        Assert.True(distance > panel.ViewportHeight * 0.85);
        for (int i = 10; i >= 3; i--)
        {
            shift.Y = Math.Round(distance * i / 10);
            AssertCovered(panel, pane.Feed);
        }

        pane.Paused = true;
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        AssertCovered(panel, pane.Feed);
        ChatLine skipped = Assert.IsType<ChatLine>(pane.Feed.Items[^60]);
        Assert.Equal(561, skipped.Sequence);
        pane.Feed.ScrollIntoView(skipped);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var item = pane.Feed.ItemContainerGenerator.ContainerFromItem(skipped);
        ListBoxItem row = Assert.IsType<ListBoxItem>(item);
        Assert.Same(skipped, row.DataContext);
        Assert.InRange(row.TranslatePoint(default, pane.Feed).Y, -1, pane.Feed.ActualHeight - 1);
        AssertCovered(panel, pane.Feed);
        double offset = panel.VerticalOffset;
        Add(pane, 120);
        Assert.Equal(offset, panel.VerticalOffset);
        Assert.Same(skipped, row.DataContext);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        AssertCovered(panel, pane.Feed);
    });

    [Fact]
    public Task InterruptedMotionContinuesFromTheCurrentVisualPosition() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessagePane pane = CreatePane(window);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        MessageStackPanel panel = Panel(pane);
        Add(pane, 1);
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
        ChatLine first = Assert.IsType<ChatLine>(pane.Feed.Items[^1]);
        var row = Assert.IsType<ListBoxItem>(pane.Feed.ItemContainerGenerator.ContainerFromItem(first));
        double before = row.TranslatePoint(default, pane.Feed).Y;
        Add(pane, 1);
        Assert.Same(first, pane.Feed.Items[^2]);
        Assert.Equal(first.Sequence + 1, Assert.IsType<ChatLine>(pane.Feed.Items[^1]).Sequence);
        Assert.InRange(Math.Abs(row.TranslatePoint(default, pane.Feed).Y - before), 0, 1);
        Add(pane, 1);
        Assert.Same(first, pane.Feed.Items[^3]);
        Assert.InRange(Math.Abs(row.TranslatePoint(default, pane.Feed).Y - before), 0, 1);
        await Task.Delay(230);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
    });

    [Fact]
    public Task NoMovementOnShortListsOrWhenReplacingHistory() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessagePane pane = CreatePane(window, 1);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Add(pane, 1);
        Assert.True(Panel(pane).RenderTransform.Value.IsIdentity);
        Add(pane, 500, animate: false);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.True(Panel(pane).RenderTransform.Value.IsIdentity);
        Add(pane, 1);
        Assert.True(Panel(pane).RenderTransform.Value.OffsetY > 0);
        pane.Clear();
        Assert.Empty(pane.Feed.Items);
        Add(pane, 500);
        Assert.True(Panel(pane).RenderTransform.Value.IsIdentity);
    });
}
