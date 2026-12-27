using System.Security;

namespace DanmakuLite.Bilibili.Audio;

/// <summary>定位本机可执行的 FFmpeg。</summary>
public static class FfmpegLocator
{
    private const string Executable = "ffmpeg.exe";

    /// <summary>优先使用手动路径。未指定时检查安装目录和搜索路径。</summary>
    /// <param name="preferred">用户明确选择的本地路径。</param>
    /// <returns>找到的完整路径，指定文件失效或找不到时为空。</returns>
    public static string? Find(string? preferred = null) => Find(preferred, InstallDirectories(), SearchPaths());

    internal static string? Find(string? preferred, IEnumerable<string> locations, IEnumerable<string?> paths)
    {
        // 手动指定时只检查这一份，路径失效不能悄悄改用另一份程序。
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            return Resolve(Unquote(preferred));
        }

        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        foreach (string? directory in locations.Concat(PathDirectories(paths)))
        {
            if (!IsLocalPath(directory) || !visited.Add(directory))
            {
                continue;
            }

            if (Resolve(Path.Combine(directory, Executable)) is { } file)
            {
                return file;
            }
        }
        return null;
    }

    private static IEnumerable<string> InstallDirectories()
    {
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return Path.Combine(programs, "ffmpeg", "bin");
        yield return Path.Combine(local, "Microsoft", "WinGet", "Links");
        yield return Path.Combine(programs, "WinGet", "Links");
    }

    private static IEnumerable<string?> SearchPaths()
    {
        // 应用启动后新安装的工具可能还没有出现在本进程继承的 PATH 中。
        foreach (EnvironmentVariableTarget target in new[]
        {
            EnvironmentVariableTarget.Machine,
            EnvironmentVariableTarget.User,
                     EnvironmentVariableTarget.Process })
        {
            string? path;
            try
            {
                path = Environment.GetEnvironmentVariable("PATH", target);
            }
            catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException)
            {
                continue;
            }
            yield return path;
        }
    }

    private static IEnumerable<string> PathDirectories(IEnumerable<string?> paths)
    {
        foreach (string? path in paths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            foreach (string part in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                yield return Unquote(part);
            }
        }
    }

    private static string Unquote(string value)
    {
        string path = value.Trim();
        if (path.Contains('%'))
        {
            path = Environment.ExpandEnvironmentVariables(path).Trim();
        }

        return path is ['"', .., '"'] ? path[1..^1] : path;
    }

    private static bool IsLocalPath(string path) =>
        Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\", StringComparison.Ordinal) &&
        !path.StartsWith("//", StringComparison.Ordinal) &&
        (!OperatingSystem.IsWindows() || (char.IsAsciiLetter(path[0]) && path[1] == ':'));

    private static string? Resolve(string path)
    {
        if (!IsLocalPath(path))
        {
            return null;
        }

        try
        {
            // 检查 WinGet 链接的每一跳，跳过失效、循环、远程链接及脚本。
            FileInfo file = new(path);
            for (int i = 0; i < 8; i++)
            {
                // 映射的网络共享也有盘符，先跳过它，避免等待离线共享的响应。
                if (OperatingSystem.IsWindows() && new DriveInfo(file.FullName).DriveType == DriveType.Network)
                {
                    return null;
                }

                if (!file.Name.Equals(Executable, StringComparison.OrdinalIgnoreCase) || !file.Exists)
                {
                    return null;
                }

                if ((file.Attributes & FileAttributes.ReparsePoint) == 0)
                {
                    return file.FullName;
                }

                if (file.ResolveLinkTarget(false) is not FileInfo target || !IsLocalPath(target.FullName))
                {
                    return null;
                }

                file = target;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException)
        {
            // 某个 PATH 目录可能无权访问，继续检测余下的候选目录。
        }
        return null;
    }
}
