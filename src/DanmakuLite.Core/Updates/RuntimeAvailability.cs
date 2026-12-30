using System.IO;
using System.Security;
using Microsoft.Win32;

namespace DanmakuLite.Updates;

/// <summary>切换前按安装器使用的 x64 路径检查运行时，避免退出后才提示用户缺少框架。</summary>
internal static class RuntimeAvailability
{
    internal static bool Supports(UpdateChannel channel)
    {
        if (channel.SelfContained)
        {
            return true;
        }

        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return Supports(channel, Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"))
            || Supports(channel, Environment.GetEnvironmentVariable("DOTNET_ROOT"))
            || Supports(channel, InstalledRoot())
            || Supports(channel, Path.Combine(programs, "dotnet"));
    }

    internal static bool Supports(UpdateChannel channel, string? root)
    {
        if (channel.SelfContained)
        {
            return true;
        }
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
        {
            return false;
        }

        try
        {
            return HasRelease(root, "Microsoft.NETCore.App", "coreclr.dll")
                && (!channel.IsWpf || HasRelease(root, "Microsoft.WindowsDesktop.App", "PresentationFramework.dll"));
        }
        catch (Exception error) when (error is IOException or SecurityException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool HasRelease(string root, string framework, string library)
    {
        string path = Path.Combine(root, "shared", framework);
        return Directory.Exists(path) && Directory.EnumerateDirectories(path, "10.0.*").Any(folder =>
            UpdateRelease.ParseStableVersion(Path.GetFileName(folder)) is { Major: 10, Minor: 0 }
            && File.Exists(Path.Combine(folder, library)));
    }

    private static string? InstalledRoot()
    {
        try
        {
            using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using RegistryKey? key = machine.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64");
            return key?.GetValue("InstallLocation") as string;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }
}
