using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;

namespace DanmakuLite.Services.Ffmpeg;

internal static class FfmpegInstaller
{
    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
        Environment.SpecialFolderOption.DoNotVerify);
    private static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData,
        Environment.SpecialFolderOption.DoNotVerify);

    internal static bool IsAvailable => File.Exists(CreateWinGetStartInfo(LocalAppData)?.FileName);
    internal static bool IsChocolateyAvailable => File.Exists(CreateChocolateyStartInfo(ProgramData)?.FileName);

    internal static Task<int> InstallAsync(CancellationToken ct) =>
        RunAsync("WinGet", CreateWinGetStartInfo(LocalAppData), ct);

    internal static Task<int> InstallWithChocolateyAsync(CancellationToken ct) =>
        RunAsync("Chocolatey", CreateChocolateyStartInfo(ProgramData), ct);

    internal static ProcessStartInfo? CreateWinGetStartInfo(string localAppData) =>
        CreateStartInfo(localAppData, @"Microsoft\WindowsApps\winget.exe",
            "install", "--id", "Gyan.FFmpeg.Essentials", "--exact", "--source", "winget",
            "--scope", "user", "--no-upgrade", "--silent", "--disable-interactivity");

    internal static ProcessStartInfo? CreateChocolateyStartInfo(string programData) =>
        CreateStartInfo(programData, @"chocolatey\bin\choco.exe",
            "install", "ffmpeg", "--yes", "--no-progress", "--source=https://community.chocolatey.org/api/v2/");

    private static ProcessStartInfo? CreateStartInfo(string root, string relativePath, params string[] arguments)
    {
        // 特殊目录可能为空或被重定向到网络位置。绝不回退到当前目录或 PATH。
        if (!Path.IsPathFullyQualified(root) || !char.IsAsciiLetter(root[0]) || root[1] != ':')
        {
            return null;
        }

        if (new DriveInfo(root).DriveType == DriveType.Network)
        {
            return null;
        }

        string executable = Path.Combine(root, relativePath);
        ProcessStartInfo info = new(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable),
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    private static async Task<int> RunAsync(string name, ProcessStartInfo? info, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (info == null || !File.Exists(info.FileName))
        {
            throw new InvalidOperationException($"未找到 {name}，请手动安装 FFmpeg。");
        }

        using Process process = new();
        process.StartInfo = info;
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException();
            }

            Task exit = process.WaitForExitAsync(timeout.Token);
            // 应用退出时同步请求结束本次安装，不依赖 UI 线程继续调度。
            using CancellationTokenRegistration stop = timeout.Token.Register(static state =>
            {
                if (state is Process running)
                {
                    Stop(running);
                }
            }, process);
            await exit.ConfigureAwait(false);
            timeout.Token.ThrowIfCancellationRequested();
            return process.ExitCode;
        }
        catch (OperationCanceledException error)
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException($"{name} 安装 FFmpeg 超时，请检查网络后重试。", error);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException
            or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            Stop(process);
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException($"无法运行 {name}，请检查安装权限或手动安装 FFmpeg。", error);
        }
    }

    private static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException
            or UnauthorizedAccessException or SecurityException or AggregateException)
        { }
    }
}
