using Avalonia.Input;
using DanmakuLite.Desktop.Controls.Virtualization;
using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessageScrollTests(UiHost ui)
{
    [Theory]
    [InlineData(1, 16)]
    [InlineData(3, 48)]
    [InlineData(6, 96)]
    [InlineData(-1, 365)]
    [InlineData(0, 365)]
    public void WindowsWheelSettingsUseTheSameStepAsTheWpfList(int lines, double expected) =>
        Assert.Equal(expected, FeedPanel.WheelDistance(lines, 365));

    [Fact]
    public Task LiveAppendContinuesFromTheVisiblePositionAndPauseNeverReplaysTheBacklog() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            MessagePane pane = await Open(window);
            FeedController feed = window.Shell.Timeline.Feed;
            FeedPanel panel = pane.Viewport;
            Control anchor = Tail(pane);
            double before = Top(anchor, pane);
            Append(window, 1);
            Assert.InRange(Shift(panel), 1, 80);
            Assert.False(panel.IsWheelScrolling);
            Assert.InRange(Math.Abs(Top(anchor, pane) - before), 0, 1);
            Assert.False(pane.IsReading(pane.Feed.Items[^1]));
            CheckCoverage(pane);
            AtEnd(pane);

            double first = Shift(panel);
            anchor = Tail(pane);
            before = Top(anchor, pane);
            Append(window, 2);
            Assert.True(Shift(panel) > first);
            Assert.InRange(Math.Abs(Top(anchor, pane) - before), 0, 1);
            CheckCoverage(pane);
            AtEnd(pane);
            await Settle(window, pane);
            Assert.True(pane.IsReading(pane.Feed.Items[^1]));

            Append(window, 3);
            Assert.True(Shift(panel) > 0);
            feed.TogglePause();
            window.UpdateLayout();
            Assert.Equal(0, Shift(panel));
            Assert.True(pane.Paused);
            ChatLine paused = pane.Feed.Items[^1];
            Append(window, 4, 70);
            Assert.Same(paused, pane.Feed.Items[^1]);
            Assert.Equal(0, Shift(panel));
            feed.TogglePause();
            window.UpdateLayout();
            Assert.False(pane.Paused);
            Assert.NotSame(paused, pane.Feed.Items[^1]);
            Assert.Equal(0, Shift(panel));
            AtEnd(pane);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task BurstsJoinTwoScreensWithoutCreatingEveryIntermediateRow() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            MessagePane pane = await Open(window);
            int prepared = 0;
            pane.Messages.ContainerPrepared += (_, _) => prepared++;
            Control previous = Tail(pane);
            double before = Top(previous, pane);
            Append(window, 100, 80);
            FeedPanel panel = pane.Viewport;
            Assert.True(Shift(panel) >= panel.Viewport.Height - 1);
            Assert.InRange(Math.Abs(Top(previous, pane) - before), 0, 1);
            Assert.InRange(prepared, 2, 26);
            Assert.InRange(pane.Messages.GetRealizedContainers().Count(), 4, 48);
            CheckCoverage(pane);
            AtEnd(pane);
            await Settle(window, pane);
            Assert.InRange(pane.Messages.GetRealizedContainers().Count(), 2, 26);
            Assert.False(previous.IsVisible && previous.IsAttachedToVisualTree());
            Assert.True(panel.Children.Count <= pane.Messages.GetRealizedContainers().Count() + FeedPanel.SpareLimit);
            Append(window, 180, 3);
            Assert.True(Shift(panel) > 0);
            window.Shell.ChangeMode();
            window.UpdateLayout();
            Assert.Equal(0, Shift(panel));
            Assert.All(window.Shell.Timeline.Feed.Panes, p => Assert.Equal(0, Shift(p.Viewport)));
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task SuccessiveBurstsStayBoundedDuringTrimmingAndLateLineHeightChanges() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            MessagePane pane = await Open(window);
            for (int i = 0; i < 28; i++)
            {
                Append(window, 100 + 30 * i, 30);
                CheckCoverage(pane);
                AtEnd(pane);
                Assert.InRange(pane.Messages.GetRealizedContainers().Count(), 2, 48);
                Assert.InRange(pane.Viewport.Children.Count, 2, 48 + FeedPanel.SpareLimit);
                Control tail = Tail(pane);
                tail.Height = tail.Bounds.Height + 17;
                window.UpdateLayout();
                CheckCoverage(pane);
                tail.ClearValue(Control.HeightProperty);
                window.UpdateLayout();
                CheckCoverage(pane);
            }
            await Settle(window, pane);
            AtEnd(pane);
            Assert.All(pane.Messages.GetRealizedContainers(), row =>
            {
                int index = pane.Messages.IndexFromContainer(row);
                Assert.Same(pane.Feed.Items[index], row.DataContext);
                Assert.True(row.Bounds.Top < pane.Viewport.Viewport.Height);
                Assert.True(row.Bounds.Bottom > 0);
            });
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task DisabledMotionNeverRetainsRowsOrAnimatesOnResume() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            MessagePane pane = await Open(window);
            FeedPanel panel = pane.Viewport;
            Append(window, 1);
            Assert.True(Shift(panel) > 0);
            window.Context.Settings.AnimationMode = AnimationMode.Off;
            window.Shell.ApplySettings();
            window.UpdateLayout();
            Assert.Equal(0, Shift(panel));
            Append(window, 2, 60);
            Assert.Equal(0, Shift(panel));
            Assert.True(panel.ClipToBounds);
            Assert.InRange(pane.Messages.GetRealizedContainers().Count(), 2, 24);
            AtEnd(pane);
        }
        finally
        {
            window.Close();
        }
    });

    private static void Append(MainWindow window, int first, int count = 1)
    {
        FeedController feed = window.Shell.Timeline.Feed;
        for (int i = first; i < first + count; i++)
        {
            string text = i % 5 == 0
                ? $"第 {i} 条，今天的下一首歌曲是什么？还想再多听一会儿，等着看大家一起唱的那一段。"
                : $"第 {i} 条";
            feed.Timeline.Accept(new LiveMessage(MessageKind.Chat, "听众", text,
                DateTimeOffset.UnixEpoch, $"test-{i}")
            { Event = LiveEventKind.Chat });
        }
        feed.Tick();
        window.UpdateLayout();
    }

    private static Control Tail(MessagePane pane) =>
        Assert.IsType<MessageRow>(pane.Messages.ContainerFromIndex(pane.Feed.Items.Count - 1));

    [Fact]
    public Task WheelMovesOnlyTheVisualRowsAndCanReverseBeforeTheFirstSlideEnds() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            MessagePane pane = await Open(window);
            FeedPanel panel = pane.Viewport;
            double tail = panel.Offset.Y;
            Point at = panel.TranslatePoint(new Point(45, 90), window)!.Value;
            window.MouseMove(at);
            Control anchor = Middle(pane);
            double before = Top(anchor, pane);
            double start = 0;
            panel.PropertyChanged += (_, change) =>
            {
                if (change.Property == Visual.RenderTransformProperty && change.NewValue != null)
                {
                    start = Shift(panel);
                }
            };
            window.MouseWheel(at, new Vector(0, 1));
            window.UpdateLayout();
            Assert.True(pane.Paused);
            Assert.True(panel.Offset.Y < tail);
            Assert.InRange(Shift(panel), -48, -1);
            double beginning = Top(anchor, pane) - Shift(panel) + start;
            Assert.True(Math.Abs(beginning - before) <= 1,
                $"滚动前 {before}，初始位移 {start}，当前 {Top(anchor, pane)}，当前位移 {Shift(panel)}");
            CheckCoverage(pane);
            window.MouseWheel(at, new Vector(0, 1));
            window.UpdateLayout();
            Assert.InRange(Shift(panel), -96, -1);
            CheckCoverage(pane);
            window.MouseWheel(at, new Vector(0, -1));
            window.UpdateLayout();
            Assert.True(pane.Paused);
            CheckCoverage(pane);
            await Settle(window, pane);
            window.MouseWheel(at, new Vector(0, -1));
            window.UpdateLayout();
            Assert.InRange(Shift(panel), 1, 48);
            CheckCoverage(pane);
            await Settle(window, pane);
            Assert.False(pane.Paused);
            AtEnd(pane);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task KeyboardNavigationAndResizingDiscardOutgoingRows() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            MessagePane pane = await Open(window);
            FeedPanel panel = pane.Viewport;
            Point at = panel.TranslatePoint(new Point(45, 90), window)!.Value;
            window.MouseMove(at);
            window.MouseWheel(at, new Vector(0, 1), RawInputModifiers.Shift);
            window.UpdateLayout();
            Assert.False(pane.Paused);
            AtEnd(pane);
            window.MouseWheel(at, new Vector(0, 1));
            window.UpdateLayout();
            Assert.True(panel.IsWheelScrolling);
            window.Height += 32;
            window.UpdateLayout();
            Assert.Equal(0, Shift(panel));
            Assert.True(panel.ClipToBounds);
            Assert.True(Middle(pane).Focus());
            window.MouseWheel(at, new Vector(0, 1));
            window.UpdateLayout();
            Assert.True(panel.IsWheelScrolling);
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Home, RawInputModifiers.None);
            window.UpdateLayout();
            Assert.Equal(0, Shift(panel));
            Assert.True(panel.ClipToBounds);
            CheckCoverage(pane);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TurningAnimationsOffOrJumpingWithTheScrollbarStopsAWheelSlide() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            MessagePane pane = await Open(window);
            FeedPanel panel = pane.Viewport;
            Point at = panel.TranslatePoint(new Point(45, 90), window)!.Value;
            window.MouseMove(at);
            window.MouseWheel(at, new Vector(0, 1));
            window.UpdateLayout();
            Assert.True(panel.IsWheelScrolling);
            panel.Offset -= new Vector(0, 172);
            window.UpdateLayout();
            Assert.Equal(0, Shift(panel));
            CheckCoverage(pane);
            window.MouseWheel(at, new Vector(0, -1));
            window.UpdateLayout();
            Assert.True(panel.IsWheelScrolling);
            window.Context.Settings.AnimationMode = AnimationMode.Off;
            window.Shell.ApplySettings();
            window.UpdateLayout();
            Assert.Equal(0, Shift(panel));
            double previous = panel.Offset.Y;
            window.MouseWheel(at, new Vector(0, 1));
            window.UpdateLayout();
            Assert.True(panel.Offset.Y < previous);
            Assert.Equal(0, Shift(panel));
            Assert.True(panel.ClipToBounds);
        }
        finally
        {
            window.Close();
        }
    });

    private static async Task<MessagePane> Open(MainWindow window)
    {
        window.Show();
        await window.Ready;
        window.Context.Settings.AnimationMode = AnimationMode.Always;
        window.Shell.ApplySettings();
        window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
        MessagePane pane = window.Shell.Timeline.Feed.Panes.First();
        Assert.True(pane.Viewport.Offset.Y > 100);
        Assert.Equal(0, Shift(pane.Viewport));
        return pane;
    }

    private static double Shift(FeedPanel panel) => panel.RenderTransform?.Value.M32 ?? 0;

    private static Control Middle(MessagePane pane) => pane.Messages.GetRealizedContainers()
        .MinBy(row => Math.Abs(row.Bounds.Center.Y - pane.Viewport.Viewport.Height / 2))!;

    private static double Top(Control row, MessagePane pane) => row.TranslatePoint(default, pane.Messages)!.Value.Y;

    private static void AtEnd(MessagePane pane)
    {
        FeedPanel panel = pane.Viewport;
        Assert.InRange(Math.Abs(panel.Extent.Height - panel.Viewport.Height - panel.Offset.Y), 0, 1);
    }

    private static void CheckCoverage(MessagePane pane)
    {
        double bottom = 0;
        foreach (Control row in pane.Messages.GetRealizedContainers().OrderBy(row => row.Bounds.Y))
        {
            double top = Top(row, pane);
            Assert.True(top <= bottom + 1, $"滚动中出现空隙 {bottom} 到 {top}");
            bottom = top + row.Bounds.Height;
        }
        Assert.True(bottom >= pane.Viewport.Viewport.Height - 1, $"列表底部只覆盖到 {bottom}");
    }

    private static async Task Settle(Window window, MessagePane pane)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(3));
        while (Shift(pane.Viewport) != 0)
        {
            await Task.Delay(15, timeout.Token);
            window.UpdateLayout();
        }
        window.UpdateLayout();
        Assert.True(pane.Viewport.ClipToBounds);
        Assert.False(pane.Viewport.IsWheelScrolling);
        CheckCoverage(pane);
    }
}
