using Microsoft.Win32.SafeHandles;

namespace DanmakuLite.Interop;

internal sealed class ScreenDc : SafeHandleZeroOrMinusOneIsInvalid
{
    public ScreenDc() : base(true) { }

    internal uint GetPixel(int x, int y) => NativeMethods.GetPixel(this, x, y);

    protected override bool ReleaseHandle() => NativeMethods.ReleaseDc(0, handle) != 0;
}
