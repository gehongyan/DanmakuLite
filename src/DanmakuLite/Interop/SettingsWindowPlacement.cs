using System.Windows.Interop;
using DanmakuLite.Models;
using static DanmakuLite.Interop.NativeMethods;
using FormsScreen = System.Windows.Forms.Screen;
using Rectangle = System.Drawing.Rectangle;

namespace DanmakuLite.Interop;

// 设置和扫码共用主窗口。跨屏时，原点和工作区始终使用桌面物理像素，只有窗口尺寸使用 DIP。
internal sealed record SettingsWindowPlacement(Rectangle Origin, DpiScale Dpi, double? StripWidth)
{
    internal static readonly Size Preferred = new(800, 820);
    internal static readonly Size Default = new(AppSettings.DefaultWidth, AppSettings.DefaultHeight);

    internal static SettingsWindowPlacement Capture(Window window, bool strip)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(window);
        nint handle = new WindowInteropHelper(window).Handle;
        Rectangle origin = handle != 0 && GetWindowRect(handle, out WindowRect rect) != 0
            ? Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)
            : new Rectangle((int)Math.Round(window.Left * dpi.DpiScaleX), (int)Math.Round(window.Top * dpi.DpiScaleY),
                (int)Math.Round(window.Width * dpi.DpiScaleX), (int)Math.Round(window.Height * dpi.DpiScaleY));
        return new(origin, dpi, strip ? window.Width : null);
    }

    internal static Rectangle Fit(Rectangle area, DpiScale dpi, Size size, Rectangle? origin = null)
    {
        int width = (int)Math.Round(size.Width * dpi.DpiScaleX);
        int height = (int)Math.Round(size.Height * dpi.DpiScaleY);
        int left = origin?.Left ?? area.Left + (area.Width - width) / 2;
        int top = origin?.Top ?? area.Top + (area.Height - height) / 2;
        WindowRect target = new()
        { Left = left, Top = top, Right = left + width, Bottom = top + height };
        return target.ConstrainTo(area);
    }

    internal static void Center(Window window, Size size)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        Rectangle area = FormsScreen.FromHandle(handle).WorkingArea;
        Place(window, handle, area, VisualTreeHelper.GetDpi(window), size, null);
    }

    internal void Restore(Window window)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        // 在设置页拖到另一块屏幕也应回到原来的屏幕。如果屏幕已移除，选最近的可用工作区。
        FormsScreen screen = FormsScreen.FromRectangle(Origin);
        DpiScale dpi = screen.Equals(FormsScreen.FromHandle(handle)) ? VisualTreeHelper.GetDpi(window) : Dpi;
        Place(window, handle, screen.WorkingArea, dpi, new Size(window.Width, window.Height), Origin);
    }

    private static void Place(Window window, nint handle, Rectangle area, DpiScale dpi, Size size, Rectangle? origin)
    {
        if (area.Width <= 0 || area.Height <= 0)
        {
            window.Width = size.Width;
            window.Height = size.Height;
            return;
        }
        Rectangle target = Fit(area, dpi, size, origin);
        if (handle != 0 && SetWindowPos(handle, 0, target.X, target.Y, target.Width, target.Height,
                SwpNoActivate | SwpNoZOrder | SwpNoOwnerZOrder) != 0)
        {
            return;
        }

        window.Left = target.Left / dpi.DpiScaleX;
        window.Top = target.Top / dpi.DpiScaleY;
        window.Width = target.Width / dpi.DpiScaleX;
        window.Height = target.Height / dpi.DpiScaleY;
    }
}
