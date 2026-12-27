using System.IO;
using System.Security;
using Microsoft.Win32;

namespace DanmakuLite.Themes;

internal static class WindowsTheme
{
    internal static bool ReadIsLight()
    {
        try
        {
            // Windows 允许应用和任务栏使用不同的配色。只读取当前用户的应用模式。
            using RegistryKey? key =
                Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }
}
