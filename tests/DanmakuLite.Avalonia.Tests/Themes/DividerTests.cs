using Avalonia.Input;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Models.Layout;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class DividerTests(UiHost ui)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task HandleFollowsThePointerAndSavesTheNewRatio(bool rows) => ui.Run(() =>
    {
        PaneNode layout = new(FeedGroup.None, new PaneNode(FeedGroup.Chat), new PaneNode(FeedGroup.Gift), rows);
        double ratio = 0;
        PaneSplit split = new(layout, new Border(), new Border(), FeedGroup.All, value => ratio = value);
        using ThemeHost host = new(split, 780, 390);
        GridSplitter grip = Assert.Single(split.Children.OfType<GridSplitter>());
        Border halo = Part<Border>(grip, "Halo");
        Palette p = Palette.Current;
        Assert.False(halo.IsVisible);
        Assert.Equal(p.Line.Color, ColorOf(grip.Background));
        Assert.Equal(p.Handle.Color, ColorOf(grip.Foreground));
        Point at = host.Hover(grip);
        Assert.True(halo.IsVisible);
        Assert.Equal(p.Mint.Color, ColorOf(grip.Foreground));
        Assert.Equal(p.AccentLine.Color, ColorOf(grip.Background));
        Assert.Equal(p.AccentPanel.Color, ColorOf(halo.Background));
        host.Window.MouseDown(at, MouseButton.Left);
        Assert.Equal(p.PressedPanel.Color, ColorOf(halo.Background));
        Point next = at + (rows ? new Point(0, 32) : new Point(42, 0));
        host.Window.MouseMove(next, RawInputModifiers.LeftMouseButton);
        host.Window.UpdateLayout();
        host.Window.MouseUp(next, MouseButton.Left);
        Assert.InRange(ratio, 0.54, 0.60);
        Assert.Equal(p.AccentPanel.Color, ColorOf(halo.Background));
    });
}
