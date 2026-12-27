using System.Windows;
using System.Windows.Interop;
using DanmakuLite.Interop;
using DanmakuLite.Tests.Views;
using Rectangle = System.Drawing.Rectangle;

namespace DanmakuLite.Tests.Interop;

[Collection(nameof(WpfCollection))]
public sealed class SettingsWindowPlacementTests(WpfTestHost host)
{
    [Theory]
    [InlineData(1.0, 800, 820)]
    [InlineData(1.25, 1000, 1025)]
    [InlineData(1.5, 1200, 1230)]
    [InlineData(2.0, 1600, 1640)]
    public void PreferredSizeIsCenteredInTheCurrentMonitorWorkArea(double scale, int width, int height)
    {
        var area = new Rectangle(-2560, -1760, 2560, 1760);
        var target = SettingsWindowPlacement.Fit(area, new DpiScale(scale, scale), SettingsWindowPlacement.Preferred);

        Assert.Equal(new Rectangle(area.Left + (area.Width - width) / 2, area.Top + (area.Height - height) / 2,
            width, height), target);
    }

    [Theory]
    [InlineData(1366, 728, 800, 728)]
    [InlineData(600, 960, 600, 820)]
    [InlineData(240, 320, 240, 320)]
    public void OnlyTheConstrainedAxesShrink(int width, int height, int expectedWidth, int expectedHeight)
    {
        var area = new Rectangle(1920, 48, width, height);
        var target = SettingsWindowPlacement.Fit(area, new DpiScale(1, 1), SettingsWindowPlacement.Preferred);

        Assert.True(area.Contains(target));
        Assert.Equal(expectedWidth, target.Width);
        Assert.Equal(expectedHeight, target.Height);
    }

    [Fact]
    public void RestoringUsesTheDestinationHeightAndKeepsACompactStripAtTheBottomEdge()
    {
        var area = new Rectangle(-1920, 0, 1920, 1040);
        var strip = new Rectangle(-430, 986, 430, 54);
        var dpi = new DpiScale(1, 1);
        Assert.Equal(strip, SettingsWindowPlacement.Fit(area, dpi, new Size(430, 54), strip));
        Assert.Equal(new Rectangle(-430, 960, 430, 80),
            SettingsWindowPlacement.Fit(area, dpi, new Size(430, 80), strip));
        Assert.Equal(new Rectangle(-430, 592, 336, 448),
            SettingsWindowPlacement.Fit(area, dpi, SettingsWindowPlacement.Default, strip));
    }

    [Fact]
    public void RemovingTheOriginalMonitorClampsTheReturnPositionAndResetCentersTheSmallWindow()
    {
        var area = new Rectangle(0, 40, 1920, 1040);
        var origin = new Rectangle(-1600, -540, 336, 448);
        var dpi = new DpiScale(1.25, 1.25);

        Assert.Equal(new Rectangle(0, 40, 420, 560),
            SettingsWindowPlacement.Fit(area, dpi, SettingsWindowPlacement.Default, origin));
        Assert.Equal(new Rectangle(750, 280, 420, 560),
            SettingsWindowPlacement.Fit(area, dpi, SettingsWindowPlacement.Default));
    }

    [Fact]
    public Task SettingsAndLoginCanBorrowTheSameWindowWithoutLosingStripBoundsOrTopmost() => host.RunAsync(() =>
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, ShowInTaskbar = false,
            ShowActivated = false, Width = 360, Height = 54, MinWidth = 240, Topmost = true
        };
        try
        {
            new WindowInteropHelper(window).EnsureHandle();
            var size = new Size(360, 54);
            SettingsWindowPlacement.Center(window, size);
            var origin = SettingsWindowPlacement.Capture(window, strip: true);
            Assert.Equal(window.Width, origin.StripWidth);
            SettingsWindowPlacement.Center(window, SettingsWindowPlacement.Preferred);
            var settings = SettingsWindowPlacement.Capture(window, strip: false);
            Assert.Null(settings.StripWidth);
            Assert.True(settings.Origin.Height > origin.Origin.Height);
            SettingsWindowPlacement.Center(window, SettingsWindowPlacement.Default);
            SettingsWindowPlacement.Center(window, SettingsWindowPlacement.Preferred);
            window.Width = origin.StripWidth!.Value;
            window.Height = size.Height;
            origin.Restore(window);
            Assert.Equal(origin.Origin, SettingsWindowPlacement.Capture(window, strip: true).Origin);
            Assert.True(window.Topmost);
            Assert.False(window.IsVisible);
        }
        finally { window.Close(); }
    });
}
