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
}
