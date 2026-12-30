using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using DanmakuLite.Delta;
using Microsoft.Win32;

namespace DanmakuLite.Updates;

internal static class InstalledPackageCleanup
{
    internal const string Registration = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DanmakuLite";

    internal static void Schedule(CancellationToken token)
    {
        // 测试宿主和预览构建不参与正式版的清理。
        if (UpdateRelease.ParseStableVersion(AppVersion.Display) is not { } current)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                // 试启动期间注册表仍指向旧版本，等启动器完成提交后再识别安装记录。
                await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
                if (InstalledLayout.Find() != null)
                {
                    RemoveOlder(UpdatePackageCache.Folder, current, token);
                    return;
                }
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(Registration);
                if (key != null && IsInstalled(Environment.ProcessPath, current,
                    key.GetValue("InstallLocation") as string, key.GetValue("DisplayVersion") as string))
                {
                    RemoveOlder(UpdatePackageCache.Folder, current, token);
                }
            }
            catch (Exception error) when (CanSkip(error))
            {
                // 缺少安装记录、目录不可用或没有权限时保留原文件，不影响启动和更新。
            }
        }, token);
    }

    internal static bool IsInstalled(string? process, Version current, string? folder, string? version) =>
        version == current.ToString() && folder != null && Path.IsPathFullyQualified(folder)
        && string.Equals(process, Path.Combine(folder, "DanmakuLite.exe"), StringComparison.OrdinalIgnoreCase);

    internal static void RemoveOlder(string directory, Version current, CancellationToken token)
    {
        if (token.IsCancellationRequested || UpdatePackageCache.IsRedirected(directory) || !Directory.Exists(directory))
        {
            return;
        }

        EnumerationOptions options = new()
        {
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System
                | FileAttributes.ReadOnly
        };
        foreach (string path in Directory.EnumerateFiles(directory, "DanmakuLite-*-win-x64.dldelta", options))
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            try
            {
                if (IsAppliedPatch(path, current))
                {
                    UpdatePackageCache.CheckPath(path);
                    File.Delete(path);
                }
            }
            catch (Exception error) when (CanSkip(error))
            {
                // 下载或更新仍在使用的补丁留待下次启动再清理。
            }
        }

        foreach (string path in Directory.EnumerateFiles(directory, "DanmakuLite-*-win-x64-Setup.exe", options))
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            try
            {
                // 旧客户端没有保存签名清单。额外核对安装器的版本资源，避免仅凭扩展名或近似文件名删除。
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                if (!token.IsCancellationRequested && info.CompanyName == "DanmakuLite" && info.ProductName == "浮幕"
                    && info.FileDescription == "浮幕桌面弹幕姬安装程序"
                    && IsOlderInstaller(Path.GetFileName(path), info.ProductVersion, current))
                {
                    UpdatePackageCache.CheckPath(path);
                    File.Delete(path);
                }
            }
            catch (Exception error) when (CanSkip(error))
            {
                // 锁定或不可识别的文件留在原处，继续检查其他版本。
            }
        }
    }

    private static bool IsAppliedPatch(string path, Version current)
    {
        string name = Path.GetFileName(path);
        string[] fields = name.Split('-');
        if (fields.Length != 8 || UpdateRelease.ParseStableVersion(fields[1]) is not { } target || target > current
            || UpdateRelease.ParseStableVersion(fields[5]) is not { } from || from >= target
            || !UpdateChannel.All.Any(channel => channel.DeltaName(target, from) == name))
        {
            return false;
        }

        UpdatePackageCache.CheckPath(path);
        using FileStream file = File.OpenRead(path);
        return DeltaPackage.HasHeader(file);
    }

    internal static bool IsOlderInstaller(string fileName, string? productVersion, Version current) =>
        UpdateRelease.ParseStableVersion(productVersion) is { } version && version < current
        && UpdateChannel.All.Any(channel => fileName == channel.InstallerName(version));

    private static bool CanSkip(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException or Win32Exception
            or InvalidOperationException or ArgumentException or NotSupportedException;
}
