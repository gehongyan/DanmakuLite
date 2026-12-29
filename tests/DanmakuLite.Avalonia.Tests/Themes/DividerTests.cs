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
    public Task HomeAndDoubleClickEqualizeOnlyTheFocusedDivider(bool rows) => ui.Run(() =>
    {
        List<double> saved = [];
        TextBox input = new() { Text = "保留草稿", CaretIndex = 4 };
        PaneNode layout = new(FeedGroup.None, new(FeedGroup.Chat), new(FeedGroup.Gift), rows, 0.6);
        PaneSplit split = new(layout, input, new Border(), FeedGroup.All, saved.Add);
        using ThemeHost host = new(split, 906, 506);
        GridSplitter grip = Assert.Single(split.Children.OfType<GridSplitter>());
        Window window = host.Window;
        Assert.True(input.Focus());
        Press(window, PhysicalKey.Home);
        Assert.Equal(0, input.CaretIndex);
        Assert.Empty(saved);

        Point center = host.Hover(grip);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Assert.True(grip.IsFocused);
        Press(window, PhysicalKey.Home);
        Assert.Equal(0.5, Assert.Single(saved));
        Assert.Equal(rows ? 250 : 450, FirstLength(split, rows));
        Press(window, PhysicalKey.Home);
        Press(window, PhysicalKey.Enter);
        Assert.Single(saved);

        Press(window, rows ? PhysicalKey.ArrowDown : PhysicalKey.ArrowRight);
        Assert.Equal((rows ? 250 : 450) + 4, FirstLength(split, rows));
        Assert.Equal(2, saved.Count);
        center = host.Hover(grip);
        for (int i = 0; i < 2; i++)
        {
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
        }
        window.UpdateLayout();
        Assert.Equal(0.5, saved[^1]);
        Assert.Equal(3, saved.Count);
        Assert.Equal(rows ? 250 : 450, FirstLength(split, rows));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RepeatedArrowsSaveOnceOnReleaseOrLossOfFocus(bool rows) => ui.Run(() =>
    {
        List<double> saved = [];
        Button other = new();
        PaneNode layout = new(FeedGroup.None, new(FeedGroup.Chat), new(FeedGroup.Gift), rows, 0.6);
        PaneSplit split = new(layout, new Border(), other, FeedGroup.All, saved.Add);
        using ThemeHost host = new(split, 906, 506);
        GridSplitter grip = Assert.Single(split.Children.OfType<GridSplitter>());
        Assert.True(grip.Focus());
        PhysicalKey arrow = rows ? PhysicalKey.ArrowDown : PhysicalKey.ArrowRight;
        int total = rows ? 500 : 900;
        for (int i = 1; i <= 3; i++)
        {
            host.Window.KeyPressQwerty(arrow, RawInputModifiers.None);
            host.Window.UpdateLayout();
            Assert.Equal(total * 0.6 + i * 4, FirstLength(split, rows));
            Assert.Empty(saved);
        }
        host.Window.KeyReleaseQwerty(arrow, RawInputModifiers.None);
        Assert.Equal(0.6 + 12d / total, Assert.Single(saved), 6);
        host.Window.KeyPressQwerty(arrow, RawInputModifiers.None);
        Assert.True(other.Focus());
        host.Window.KeyReleaseQwerty(arrow, RawInputModifiers.None);
        Assert.Equal(2, saved.Count);
        Assert.Equal(0.6 + 16d / total, saved[^1], 6);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EscapeDuringDragRestoresTheRatioAndSkipsSaving(bool rows) => ui.Run(() =>
    {
        List<double> saved = [];
        PaneNode layout = new(FeedGroup.None, new(FeedGroup.Chat), new(FeedGroup.Gift), rows, 0.6);
        PaneSplit split = new(layout, new Border(), new Border(), FeedGroup.All, saved.Add);
        using ThemeHost host = new(split, 906, 506);
        GridSplitter grip = Assert.Single(split.Children.OfType<GridSplitter>());
        Point start = host.Hover(grip);
        Point next = start + (rows ? new Point(0, 30) : new Point(30, 0));
        double original = FirstLength(split, rows);
        host.Window.MouseDown(start, MouseButton.Left);
        host.Window.MouseMove(next, RawInputModifiers.LeftMouseButton);
        host.Window.UpdateLayout();
        Assert.Equal(original + 30, FirstLength(split, rows));
        Press(host.Window, PhysicalKey.Escape);
        host.Window.MouseUp(next, MouseButton.Left);
        host.Window.UpdateLayout();
        Assert.Equal(original, FirstLength(split, rows));
        Assert.Empty(saved);
    });

    private static double FirstLength(PaneSplit split, bool rows) =>
        rows ? split.RowDefinitions[0].ActualHeight : split.ColumnDefinitions[0].ActualWidth;

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        window.UpdateLayout();
    }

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
