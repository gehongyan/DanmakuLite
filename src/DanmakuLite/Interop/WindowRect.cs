using System.Drawing;
using System.Runtime.InteropServices;

namespace DanmakuLite.Interop;

[StructLayout(LayoutKind.Sequential)]
internal record struct WindowRect
{
    internal const double ResizeEdge = 5;

    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public readonly Rectangle ConstrainTo(Rectangle area)
    {
        int width = Math.Min(Right - Left, area.Width);
        int height = Math.Min(Bottom - Top, area.Height);
        return new Rectangle(
            Math.Clamp(Left, area.Left, area.Right - width),
            Math.Clamp(Top, area.Top, area.Bottom - height),
            width, height);
    }

    public readonly WindowHit HitTest(nint position, DpiScale dpi, bool horizontalOnly = false)
    {
        // 左侧或上方副屏的坐标可以为负值。两份坐标都按有符号的 16 位数读取。
        int x = unchecked((short)position);
        int y = unchecked((short)(position >> 16));
        double left = (x - Left) / dpi.DpiScaleX;
        double top = (y - Top) / dpi.DpiScaleY;
        double right = (Right - 1 - x) / dpi.DpiScaleX;
        double bottom = (Bottom - 1 - y) / dpi.DpiScaleY;

        const double edge = ResizeEdge;
        const double corner = 16;
        if (horizontalOnly)
        {
            return left < edge ? WindowHit.Left : right < edge ? WindowHit.Right : WindowHit.Client;
        }

        if (left < corner && top < corner)
        {
            return WindowHit.TopLeft;
        }

        if (right < corner && top < corner)
        {
            return WindowHit.TopRight;
        }

        if (left < corner && bottom < corner)
        {
            return WindowHit.BottomLeft;
        }

        if (right < corner && bottom < corner)
        {
            return WindowHit.BottomRight;
        }

        if (left < edge)
        {
            return WindowHit.Left;
        }

        if (right < edge)
        {
            return WindowHit.Right;
        }

        if (top < edge)
        {
            return WindowHit.Top;
        }

        if (bottom < edge)
        {
            return WindowHit.Bottom;
        }

        return WindowHit.Client;
    }
}
