using System.Diagnostics;
using System.IO;

namespace DanmakuLite.Updates;

/// <summary>完整包持有只读句柄，增量包持有安装锁，直到启动安装器或放弃本次安装。</summary>
internal sealed class PreparedUpdate(string path, IDisposable lease, InstalledLayout? layout = null) : IDisposable
{
    internal string Path { get; } = path;
    internal bool IsDelta => layout != null;

    internal void Launch(UpdateRelease update, bool switching)
    {
        if (!update.IsEligible(AppVersion.Current, UpdateChannel.Current, switching))
        {
            throw new InvalidOperationException("安装通道或目标版本不正确。");
        }

        if (layout != null)
        {
            layout.Activate(update);
        }
        else
        {
            UpdatePackageCache.CheckPath(Path);
            Start(Path, "/UPDATE");
        }
    }

    internal static void Start(string path, string verb)
    {
        using Process process = Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            WorkingDirectory = System.IO.Path.GetDirectoryName(path),
            ArgumentList = { verb }
        }) ?? throw new InvalidOperationException("无法启动更新程序。");
    }

    public void Dispose() => lease.Dispose();
}
