namespace DanmakuLite.Interop;

internal static class WindowHitTesting
{
    internal static WindowHit HitTest(
        this WindowRect bounds,
        nint position,
        DpiScale dpi,
        bool horizontalOnly = false)
    {
        // 左侧或上方副屏的坐标可以为负值。两份坐标都按有符号的 16 位数读取。
        int x = unchecked((short)position);
        int y = unchecked((short)(position >> 16));
        double left = (x - bounds.Left) / dpi.DpiScaleX;
        double top = (y - bounds.Top) / dpi.DpiScaleY;
        double right = (bounds.Right - 1 - x) / dpi.DpiScaleX;
        double bottom = (bounds.Bottom - 1 - y) / dpi.DpiScaleY;

        const double edge = WindowRect.ResizeEdge;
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
