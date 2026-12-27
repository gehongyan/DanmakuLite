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
        List<Size> completed = [];
        viewport.ResizeCompleted += completed.Add;
        for (int i = 1; i <= 120; i++)
        {
            viewport.BeginResize();
            SizeTo(400 + i * 4, 320 - i);
            Assert.Equal(new Size(400, 320), body.RenderSize);
            Assert.Equal(320 - i, body.TranslatePoint(new Point(0, 320), viewport).Y);
        }

        Assert.True(viewport.IsResizing);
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
    public Task UnloadingDuringResizeCancelsThePreviewWithoutRebuildingPanels() => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Resize cancellation") { WindowStyle = 0 });
        ResizeViewport viewport = new() { Child = new Grid(), Width = 480, Height = 320 };
        source.RootVisual = viewport;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        int completed = 0;
        viewport.ResizeCompleted += _ => completed++;
        viewport.BeginResize();
        Assert.True(viewport.IsResizing);

        source.RootVisual = null;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.False(viewport.IsResizing);
        viewport.FinishResize();
        Assert.Equal(0, completed);
    });
}
