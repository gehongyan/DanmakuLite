using Microsoft.Win32.SafeHandles;

namespace DanmakuLite.Interop;

internal sealed class ScreenDc : SafeHandleZeroOrMinusOneIsInvalid
{
    public ScreenDc() : base(true) { }

    protected override bool ReleaseHandle() => NativeMethods.ReleaseDC(0, handle) != 0;
}
