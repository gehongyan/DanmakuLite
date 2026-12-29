using Avalonia.Input;
using DanmakuLite.Desktop.Controls.Virtualization;
using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessageScrollTests(UiHost ui)
{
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
