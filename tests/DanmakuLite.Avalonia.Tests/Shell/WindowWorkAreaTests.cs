using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class WindowWorkAreaTests(UiHost ui)
{
    [Theory]
    [InlineData(1, -336, -448)]
    [InlineData(1.25, -420, -560)]
    [InlineData(1.5, -504, -672)]
    [InlineData(2, -672, -896)]
    public void ConstrainFitsTheWholeWindowOnAScaledSecondaryScreen(double scale, int x, int y)
    {
        PixelRect work = new(-1920, -1040, 1920, 1040);
        PixelPoint origin = new(-1700, -977);
        Assert.Equal(origin, WindowPlacement.Constrain(origin, work, 336, 448, scale));
        Assert.Equal(new PixelPoint(x, y), WindowPlacement.Constrain(new PixelPoint(-20, -90), work, 336, 448, scale));
        Assert.Equal(work.Position,
            WindowPlacement.Constrain(new PixelPoint(-2100, -1160), work, 336, 448, scale));
    }

    [Fact]
    public Task HeadlessWindowsNeverScheduleNativeWork() => ui.Run(() =>
    {
        Window window = new();
        WindowWorkArea area = new(window);
        try
        {
            window.Show();
            area.Check();
            Assert.False(area.Adjusting);
        }
        finally
        {
            window.Close();
        }
        area.Check();
        Assert.False(area.Adjusting);
    });
}
