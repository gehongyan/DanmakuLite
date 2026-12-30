using System.IO;
using System.Security.Cryptography;

namespace DanmakuLite.Updates;

internal static class UpdatePackageCache
{
    internal static string Folder
    {
        get
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (!Path.IsPathFullyQualified(root))
            {
                throw new InvalidOperationException("找不到本机更新目录。");
            }

            return Path.Combine(root, "DanmakuLite", "Updates");
        }
    }

    internal static void CheckPath(string path)
    {
        if (IsRedirected(path))
        {
            throw new InvalidOperationException("更新目录和安装包不能使用链接。");
        }
    }

    internal static bool IsRedirected(string path)
    {
        // 从根目录开始检查，避免通过上层的目录联接访问其他位置。
        Stack<string> parts = new();
        for (string? part = path; !string.IsNullOrEmpty(part); part = Path.GetDirectoryName(part))
        {
            parts.Push(part);
        }

        while (parts.TryPop(out string? part))
        {
            try
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                // 首次下载时文件或目录尚未创建。
                return false;
            }
        }

        return false;
    }

    internal static async Task<bool> MatchesAsync(string path, UpdateArtifact release, CancellationToken token)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        await using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (file.Length != release.Size)
        {
            return false;
        }

        byte[] actual = await SHA256.HashDataAsync(file, token).ConfigureAwait(false);
        return Convert.ToHexStringLower(actual) == release.Sha256;
    }
}
