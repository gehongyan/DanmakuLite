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

    // 窗口和工作区均使用屏幕物理像素，跨屏时不混用两侧的缩放比例。
    internal static void KeepOnScreen(nint handle, Rectangle area)
    {
        if (area.Width <= 0 || area.Height <= 0 || NativeMethods.GetWindowRect(handle, out WindowRect current) == 0)
        {
            return;
        }

        Rectangle target = current.ConstrainTo(area);
        if (target.Left == current.Left && target.Top == current.Top
            && target.Right == current.Right && target.Bottom == current.Bottom)
        {
            return;
        }

        NativeMethods.SetWindowPos(handle, 0, target.X, target.Y, target.Width, target.Height,
            NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoOwnerZOrder);
    }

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
