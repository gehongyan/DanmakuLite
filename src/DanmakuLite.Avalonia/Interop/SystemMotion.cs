using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace DanmakuLite.Desktop.Interop;

internal static partial class SystemMotion
{
    private const uint GetClientAreaAnimation = 0x1042;
    private const int RemoteSession = 0x1000;

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int SystemParametersInfoW(uint action, uint parameter, out int enabled, uint flags);

    internal static bool Allowed => OperatingSystem.IsWindows()
        && Application.Current?.PlatformSettings?.GetColorValues().ContrastPreference != ColorContrastPreference.High
        && GetSystemMetrics(RemoteSession) == 0
        && SystemParametersInfoW(GetClientAreaAnimation, 0, out int enabled, 0) != 0 && enabled != 0;
}
