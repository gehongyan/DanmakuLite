using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ResizeViewportTests(WpfTestHost host)
{
    [Fact]
    public Task ContinuousResizeReusesLayoutAndAlwaysAppliesTheFinalSize() => host.RunAsync(() =>
    {
        using HwndSource source = new(new HwndSourceParameters("Resize") { WindowStyle = 0 });
        Grid body = new();
        ResizeViewport viewport = new() { Child = body };
        source.RootVisual = viewport;
        void SizeTo(int width, int height)
        {
            viewport.Measure(new Size(width, height));
            viewport.Arrange(new Rect(0, 0, width, height));
        }

        SizeTo(400, 320);
        Assert.True(viewport.IsVisible);
        int started = 0;
        List<Size> previews = [];
        List<Size> completed = [];
        viewport.ResizeStarted += () => started++;
        viewport.ResizePreview += previews.Add;
        viewport.ResizeCompleted += completed.Add;
        for (int i = 1; i <= 120; i++)
        {
            viewport.BeginResize();
            SizeTo(400 + i * 4, 320 - i);
            Assert.Equal(new Size(400, 320), body.RenderSize);
            Assert.Equal(320 - i, body.TranslatePoint(new Point(0, 320), viewport).Y);
        }

        Assert.True(viewport.IsResizing);
        Assert.Equal(1, started);
        Assert.Empty(previews);
        Assert.Empty(completed);
        viewport.FinishResize();
        viewport.FinishResize();
        Assert.False(viewport.IsResizing);
        Assert.Equal(new Size(880, 200), Assert.Single(completed));
        SizeTo(880, 200);
        Assert.Equal(new Size(880, 200), body.RenderSize);
        SizeTo(300, 180);
        Assert.Equal(new Size(300, 180), body.RenderSize);
    });

    [Fact]
    public Task PreviewCoalescesEachBurstAndReleasesTheLatestSizeImmediately() => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Resize bursts") { WindowStyle = 0 });
        Grid body = new();
        ResizeViewport viewport = new() { Child = body, Width = 480, Height = 320 };
        source.RootVisual = viewport;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        int started = 0;
        List<Size> previews = [];
        List<Size> completed = [];
        viewport.ResizeStarted += () => started++;
        viewport.ResizePreview += previews.Add;
        viewport.ResizeCompleted += completed.Add;

        void Drag(int width, int height)
        {
            viewport.BeginResize();
            viewport.Width = width;
            viewport.Height = height;
            viewport.UpdateLayout();
        }

        async Task BurstAsync(int width, int height)
        {
            TaskCompletionSource tick = new(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnPreview(Size size) => tick.TrySetResult();
            viewport.ResizePreview += OnPreview;
            try
            {
                Size previous = body.RenderSize;
                Drag(width - 1, height + 1);
                Drag(width, height);
                Assert.Equal(previous, body.RenderSize);
                await tick.Task.WaitAsync(TimeSpan.FromSeconds(3));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Assert.Equal(new Size(width, height), body.RenderSize);
                Assert.True(viewport.IsResizing);
                Assert.Empty(completed);
            }
            finally
            {
                viewport.ResizePreview -= OnPreview;
            }
        }

        await BurstAsync(600, 310);
        await BurstAsync(800, 420);
        Drag(768, 360);
        viewport.FinishResize();
        viewport.UpdateLayout();
        Assert.Equal(1, started);
        Assert.Equal([new Size(600, 310), new Size(800, 420)], previews);
        Assert.Equal(new Size(768, 360), Assert.Single(completed));
        Assert.Equal(new Size(768, 360), body.RenderSize);
        Assert.False(viewport.IsResizing);
    });

    [Fact]
    public Task ChangesDuringPreviewWaitForLayoutAndKeepOnlyTheLatestSize() => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Resize during layout") { WindowStyle = 0 });
        Grid body = new();
        ResizeViewport viewport = new() { Child = body, Width = 420, Height = 300 };
        source.RootVisual = viewport;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        List<Size> previews = [];
        List<Size> layouts = [];
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        body.SizeChanged += (_, e) =>
        {
            layouts.Add(e.NewSize);
            if (e.NewSize.Width == 860)
            {
                ready.TrySetResult();
            }
        };
        viewport.ResizePreview += size =>
        {
            previews.Add(size);
            if (size.Width == 640)
            {
                // 当前预览还未排列子控件，下一轮尺寸已经到达。
                viewport.BeginResize();
                viewport.Width = 750;
                viewport.BeginResize();
                viewport.Width = 860;
            }
        };

        viewport.BeginResize();
        viewport.Width = 640;
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(3));
        viewport.FinishResize();
        Assert.Equal([new Size(640, 300), new Size(860, 300)], previews);
        Assert.Equal(previews, layouts);
        Assert.Equal(new Size(860, 300), body.RenderSize);
    });

    [Fact]
    public Task ReleaseDuringPreviewDoesNotCarryPendingWorkIntoTheNextDrag() => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Release before layout") { WindowStyle = 0 });
        Grid body = new();
        ResizeViewport viewport = new() { Child = body, Width = 480, Height = 300 };
        source.RootVisual = viewport;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        List<Size> completed = [];
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        viewport.ResizeCompleted += size =>
        {
            completed.Add(size);
            if (completed.Count == 2)
            {
                ready.TrySetResult();
            }
        };
        viewport.ResizePreview += _ =>
        {
            viewport.FinishResize();
            if (completed.Count == 1)
            {
                viewport.BeginResize();
                viewport.Width = 630;
            }
        };

        viewport.BeginResize();
        viewport.Width = 540;
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal([new Size(540, 300), new Size(630, 300)], completed);
        Assert.Equal(new Size(630, 300), body.RenderSize);
        Assert.False(viewport.IsResizing);
    });

    [Fact]
    public Task UnloadingDuringResizeCancelsThePreviewWithoutRebuildingPanels() => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Resize cancellation") { WindowStyle = 0 });
        ResizeViewport viewport = new() { Child = new Grid(), Width = 480, Height = 320 };
        source.RootVisual = viewport;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        int previews = 0;
        int completed = 0;
        viewport.ResizePreview += _ => previews++;
        viewport.ResizeCompleted += _ => completed++;
        viewport.BeginResize();
        Assert.True(viewport.IsResizing);

        source.RootVisual = null;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.False(viewport.IsResizing);
        viewport.FinishResize();
        Assert.Equal(0, previews);
        Assert.Equal(0, completed);
    });
}
