using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace DanmakuLite.Desktop.Interop;

internal static partial class SystemMotion
{
    private const uint GetClientAreaAnimation = 0x1042;
    private const uint GetWheelScrollLines = 0x0068;
    private const int RemoteSession = 0x1000;

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int SystemParametersInfoW(uint action, uint parameter, out int value, uint flags);

    internal static int WheelLines => OperatingSystem.IsWindows()
        && SystemParametersInfoW(GetWheelScrollLines, 0, out int lines, 0) != 0 ? lines : 3;

    internal static bool Allowed => OperatingSystem.IsWindows()
        && Application.Current?.PlatformSettings?.GetColorValues().ContrastPreference != ColorContrastPreference.High
        && GetSystemMetrics(RemoteSession) == 0
        && SystemParametersInfoW(GetClientAreaAnimation, 0, out int enabled, 0) != 0 && enabled != 0;
}
