using System.Drawing;
using System.Windows;
using DanmakuLite.Interop;

namespace DanmakuLite.Tests.Interop;

public class WindowRectTests
{
    [Theory]
    [InlineData(-1800, -850, -1800, -850)]
    [InlineData(-2200, -1100, -1920, -1040)]
    [InlineData(-100, -200, -336, -448)]
    [InlineData(3000, 200, -336, -448)]
    public void ConstrainToKeepsTheWindowInsideTheRemainingWorkArea(int x, int y, int left, int top)
    {
        WindowRect window = new()
        { Left = x, Top = y, Right = x + 336, Bottom = y + 448 };
        Rectangle workArea = new(-1920, -1040, 1920, 1040);

        Assert.Equal(new Rectangle(left, top, 336, 448), window.ConstrainTo(workArea));
    }

    [Fact]
    public void ComposerStripResizesOnlyFromLeftAndRight()
    {
        WindowRect bounds = new()
        { Right = 240, Bottom = 54 };
        DpiScale scale = new(1, 1);
        Assert.Equal(WindowHit.Left, bounds.HitTest(1, scale, true));
        Assert.Equal(WindowHit.Right, bounds.HitTest((52 << 16) | 239, scale, true));
        Assert.Equal(WindowHit.Client, bounds.HitTest(16, scale, true));
        Assert.Equal(WindowHit.Client, bounds.HitTest((53 << 16) | 120, scale, true));
    }

    [Fact]
    public void OversizedWindowShrinksOnlyAlongTheConstrainedAxis()
    {
        WindowRect window = new()
        { Left = 42, Top = -75, Right = 378, Bottom = 1300 };

        Rectangle target = window.ConstrainTo(new Rectangle(0, 36, 1280, 684));

        Assert.Equal(new Rectangle(42, 36, 336, 684), target);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void HitTestScalesAllEightResizeTargetsOnNegativeCoordinates(double scale)
    {
        WindowRect window = new()
        { Left = -1920, Top = -1040, Right = -1520, Bottom = -640 };
        DpiScale dpi = new(scale, scale);
        int edge = (int)Math.Ceiling(5 * scale);
        int corner = (int)Math.Ceiling(16 * scale);

        WindowHit At(int dx, int dy)
        {
            int x = window.Left + dx;
            int y = window.Top + dy;
            return window.HitTest((y << 16) | (x & 0xffff), dpi);
        }

        Assert.Equal(WindowHit.Left, At(edge - 1, 200));
        Assert.Equal(WindowHit.Right, At(400 - edge, 200));
        Assert.Equal(WindowHit.Top, At(200, edge - 1));
        Assert.Equal(WindowHit.Bottom, At(200, 400 - edge));
        Assert.Equal(WindowHit.TopLeft, At(corner - 1, corner - 1));
        Assert.Equal(WindowHit.TopRight, At(400 - corner, corner - 1));
        Assert.Equal(WindowHit.BottomLeft, At(corner - 1, 400 - corner));
        Assert.Equal(WindowHit.BottomRight, At(400 - corner, 400 - corner));
        Assert.Equal(WindowHit.Client, At(edge, 200));
        Assert.Equal(WindowHit.Client, At(399 - edge, 200));
        Assert.Equal(WindowHit.Client, At(corner, corner));
    }
}
