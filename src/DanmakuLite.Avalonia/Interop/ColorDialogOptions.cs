using System.Runtime.InteropServices;

namespace DanmakuLite.Desktop.Interop;

// Windows SDK commdlg.h 的 CHOOSECOLORW。窗口属于 Avalonia，对话框仅在同步调用期间借用它。
[StructLayout(LayoutKind.Sequential)]
internal struct ColorDialogOptions
{
    internal uint Size;
    internal nint Owner;
    internal nint Instance;
    internal uint Result;
    internal nint CustomColors;
    internal uint Flags;
    internal nint Data;
    internal nint Hook;
    internal nint TemplateName;
}
