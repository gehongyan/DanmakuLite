using System.Drawing;
using DanmakuLite.Interop;
using DanmakuLite.Themes;

namespace DanmakuLite.Tests.Interop;

public sealed class BackdropSamplerTests
{
    [Fact]
    public void NoInternalPointsFallsBackToEdgesAndSkipsUnavailablePixels()
    {
        WindowRect bounds = new()
        { Left = -500, Top = 0, Right = -200, Bottom = 80 };
        List<(int X, int Y)> positions = [];
        byte[] result = BackdropSampler.Sample(bounds, default, [], (x, y) =>
        {
            positions.Add((x, y));
            return y < 0 ? uint.MaxValue : 0x00808080u;
        });
        Assert.DoesNotContain(positions, p => p.X is >= -500 and < -200 && p.Y is >= 0 and < 80);
        Assert.Equal(9, result.Length);
        Assert.All(result, value => Assert.Equal(128, value));
    }

    [Theory]
    [InlineData(0x0000FF, 76)]
    [InlineData(0x00FF00, 150)]
    [InlineData(0xFF0000, 29)]
    public void UsesWindowsColorRefByteOrder(int color, int expected)
    {
        WindowRect bounds = new()
        { Right = 330, Bottom = 350 };
        byte[] result = BackdropSampler.Sample(bounds, default, [], (_, _) => (uint)color);
        Assert.Equal(12, result.Length);
        Assert.All(result, value => Assert.Equal(expected, value));
    }

    [Theory]
    [InlineData(false, 0, 230)]
    [InlineData(true, 0, 24)]
    [InlineData(false, 128, 230)]
    [InlineData(true, 128, 24)]
    [InlineData(true, 185, 190)]
    [InlineData(false, 185, 40)]
    public void InteriorBrightnessWinsEvenWhenTheSurroundingAreaIsOpposite(bool light, int alpha, int background)
    {
        WindowRect bounds = new()
        { Left = -500, Top = 20, Right = -200, Bottom = 140 };
        Point[] points = [new(-460, 42), new(-400, 56), new(-310, 75), new(-250, 80)];
        System.Windows.Media.Color tint = ThemePalette.Background(light);
        Color fill = Color.FromArgb(alpha, tint.R, tint.G, tint.B);
        uint Channel(byte tint) => (uint)((tint * alpha + background * (255 - alpha) + 127) / 255);
        uint mixed = Channel(fill.R) | Channel(fill.G) << 8 | Channel(fill.B) << 16;
        byte[] samples = BackdropSampler.Sample(bounds, fill, points, (x, y) =>
            points.Contains(new Point(x, y)) ? mixed : background > 128 ? 0u : 0xffffffu);
        Assert.Equal(points.Length, samples.Length);
        Assert.All(samples, sample => Assert.InRange(sample, background - 2, background + 2));
        BackdropThemeSelector selector = new();
        selector.Update(samples);
        Assert.Equal(background > 128, selector.IsLight);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(204)]
    [InlineData(255)]
    public void UnusableInteriorDoesNotBiasTheEdgeFallback(int alpha)
    {
        WindowRect bounds = new()
        { Right = 240, Bottom = 54 };
        Point[] points = [new(50, 10), new(100, 12), new(175, 44), new(200, 41)];
        int reads = 0;
        byte[] samples = BackdropSampler.Sample(bounds, Color.FromArgb((byte)alpha, 20, 30, 40), points, (x, y) =>
        {
            if (x < 0 || x >= 240 || y < 0 || y >= 54)
            {
                return 0xffffffu;
            }

            return ++reads <= 2 ? 0u : uint.MaxValue;
        });
        Assert.Equal(alpha == 0 ? 4 : 0, reads);
        Assert.Equal(12, samples.Length);
        Assert.All(samples, value => Assert.Equal(255, value));
    }
}
