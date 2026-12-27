using System.Runtime.InteropServices;

namespace DanmakuLite.Interop;

internal static partial class NativeMethods
{
    public const int WmSettingChange = 0x001A;
    public const int WmStyleChanging = 0x007C;
    public const int WmDisplayChange = 0x007E;
    public const int WmNcHitTest = 0x0084;
    public const int WmNcMouseMove = 0x00A0;
    public const int WmSysCommand = 0x0112;
    public const int WmSizing = 0x0214;
    public const int WmEnterSizeMove = 0x0231;
    public const int WmExitSizeMove = 0x0232;
    public const int WmDpiChanged = 0x02E0;
    public const int WmHotKey = 0x0312;
    public const int ScSize = 0xF000;
    public const int ScMaximize = 0xF030;
    public const int GwlStyle = -16;
    public const int WsMaximizeBox = 0x00010000;

    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModNoRepeat = 0x4000;
    public const uint SwpNoSize = 0x0001;
    public const uint SwpNoMove = 0x0002;
    public const uint SwpNoZOrder = 0x0004;
    public const uint SwpNoActivate = 0x0010;
    public const uint SwpFrameChanged = 0x0020;
    public const uint SwpNoOwnerZOrder = 0x0200;

    // HWND 由 WPF 持有，此处只在 UI 线程借用。
    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial int RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial int UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial int GetWindowRect(nint window, out WindowRect bounds);

    // GWL_STYLE 是 32 位样式位掩码，在 x64 上也是 LONG。
    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial int GetWindowLongW(nint window, int index);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial int SetWindowLongW(nint window, int index, int value);

    [LibraryImport("user32.dll", EntryPoint = "GetDC")]
    internal static partial ScreenDc GetDc(nint window);

    [LibraryImport("user32.dll", EntryPoint = "ReleaseDC")]
    internal static partial int ReleaseDc(nint window, nint context);

    [LibraryImport("gdi32.dll")]
    internal static partial uint GetPixel(ScreenDc context, int x, int y);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial int SetWindowPos(
        nint window,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
