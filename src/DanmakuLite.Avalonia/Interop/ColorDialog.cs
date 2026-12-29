using System.Runtime.InteropServices;

namespace DanmakuLite.Desktop.Interop;

internal static partial class ColorDialog
{
    private const uint RgbInit = 0x1;
    private const uint FullOpen = 0x2;

    [LibraryImport("comdlg32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int ChooseColorW(ref ColorDialogOptions options);

    internal static unsafe Color? Choose(Window owner, Color initial)
    {
        if (owner.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } window || window.Handle == 0)
        {
            return null;
        }

        // ChooseColorW 在返回前同步读写 16 个 COLORREF，缓冲区随本次调用自动释放。
        uint* custom = stackalloc uint[16];
        new Span<uint>(custom, 16).Fill(0xFFFFFF);
        ColorDialogOptions options = new()
        {
            Size = (uint)sizeof(ColorDialogOptions),
            Owner = window.Handle,
            Result = ToColorRef(initial),
            CustomColors = (nint)custom,
            Flags = RgbInit | FullOpen
        };
        int chosen = ChooseColorW(ref options);
        GC.KeepAlive(owner);
        return chosen != 0 ? FromColorRef(options.Result) : null;
    }

    internal static uint ToColorRef(Color color) => (uint)(color.R | color.G << 8 | color.B << 16);

    internal static Color FromColorRef(uint value) =>
        Color.FromRgb((byte)(value & 255), (byte)(value >> 8 & 255), (byte)(value >> 16 & 255));
}
