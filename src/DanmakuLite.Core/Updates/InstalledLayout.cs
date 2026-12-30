using System.IO;
using System.Security;
using Microsoft.Win32;

namespace DanmakuLite.Updates;

/// <summary>只有注册表、当前进程路径、程序版本和活动目录全部一致时才允许原位增量更新。</summary>
internal sealed record InstalledLayout(string Root, string Active)
{
    internal string Standby => Active == "A" ? "B" : "A";
    internal string Source => Path.Combine(Root, Active);
    internal string Destination => Path.Combine(Root, Standby);
    internal string Launcher => Path.Combine(Root, "DanmakuLite.exe");

    internal static InstalledLayout? Find()
    {
        if (UpdateRelease.ParseStableVersion(AppVersion.Display) is not { } version)
        {
            return null;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(InstalledPackageCleanup.Registration);
            if (key?.GetValue("UpdateProtocol") is not 1
                || key.GetValue("PendingSlot") != null || key.GetValue("TrialSlot") != null)
            {
                return null;
            }

            UpdateChannel channel = UpdateChannel.Current;
            string? active = key.GetValue("ActiveSlot") as string;
            InstalledLayout? layout = Match(key.GetValue("InstallLocation") as string,
                active, key.GetValue("DisplayVersion") as string, key.GetValue("Channel" + active) as string,
                Environment.ProcessPath, version, channel);
            return layout != null && File.Exists(layout.Launcher)
                && !UpdatePackageCache.IsRedirected(layout.Launcher)
                && !UpdatePackageCache.IsRedirected(layout.Source)
                && !UpdatePackageCache.IsRedirected(layout.Destination)
                ? layout : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or SecurityException or ArgumentException)
        {
            return null;
        }
    }

    internal static InstalledLayout? Match(
        string? root,
        string? slot,
        string? display,
        string? id,
        string? process,
        Version current,
        UpdateChannel channel)
    {
        if (root == null || !Path.IsPathFullyQualified(root) || slot is not ("A" or "B")
            || id != channel.Id || current.ToString() != display)
        {
            return null;
        }

        InstalledLayout layout = new(root, slot);
        string expected = Path.Combine(layout.Source, channel.Executable);
        return string.Equals(expected, process, StringComparison.OrdinalIgnoreCase) ? layout : null;
    }

    internal FileStream Lock()
    {
        string path = Path.Combine(Root, "update.lock");
        UpdatePackageCache.CheckPath(path);
        return File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    internal void Activate(UpdateRelease release)
    {
        if (Find() != this || release.Channel != UpdateChannel.Current)
        {
            throw new InvalidOperationException("程序目录已改变，请重新检查更新。");
        }
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(InstalledPackageCleanup.Registration, writable: true)
            ?? throw new InvalidOperationException("未找到安装记录。");
        key.SetValue("Version" + Standby, release.Version.ToString());
        key.SetValue("Channel" + Standby, release.Channel.Id);
        key.SetValue("PendingSlot", Standby);
        try
        {
            key.Flush();
            PreparedUpdate.Start(Launcher, "--update");
        }
        catch
        {
            key.DeleteValue("PendingSlot", false);
            throw;
        }
    }
}
