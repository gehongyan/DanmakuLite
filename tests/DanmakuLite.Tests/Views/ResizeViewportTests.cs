using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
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
        for (int i = 1; i <= 120; i++)
        {
            viewport.BeginResize();
            SizeTo(400 + i * 4, 320 - i);
            Assert.Equal(new Size(400, 320), body.RenderSize);
            Assert.Equal(320 - i, body.TranslatePoint(new Point(0, 320), viewport).Y);
        }

        viewport.FinishResize();
        viewport.FinishResize();
        SizeTo(880, 200);
        Assert.Equal(new Size(880, 200), body.RenderSize);
        SizeTo(300, 180);
        Assert.Equal(new Size(300, 180), body.RenderSize);
    });
}
