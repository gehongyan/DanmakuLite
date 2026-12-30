using System.Security.Cryptography;

namespace DanmakuLite.Delta;

/// <summary>安装器、启动器和差分工具使用同一张文件白名单。只允许普通文件和扁平目录。</summary>
internal static class PackageFiles
{
    internal const long MaxSize = 384L << 20;
    internal static IReadOnlyList<string> Names { get; } = LoadNames();

    private static string[] LoadNames()
    {
        using Stream stream = typeof(PackageFiles).Assembly.GetManifestResourceStream("DanmakuLite.PackageFiles")
            ?? throw new InvalidOperationException("缺少程序文件清单。");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    internal static void CheckDirectory(string directory)
    {
        if ((File.GetAttributes(directory) & (FileAttributes.Directory | FileAttributes.ReparsePoint))
            != FileAttributes.Directory)
        {
            throw new InvalidDataException("程序目录不能使用链接。");
        }
    }

    internal static FileStream Open(string directory, string name)
    {
        string path = Path.Combine(directory, name);
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
        {
            throw new InvalidDataException("程序文件不能使用链接。");
        }
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
    }

    internal static string[] List(string directory)
    {
        CheckDirectory(directory);
        List<string> names = [];
        foreach (string path in Directory.EnumerateFileSystemEntries(directory))
        {
            string name = Path.GetFileName(path);
            if (!Names.Contains(name, StringComparer.Ordinal)
                || (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            {
                throw new InvalidDataException($"程序目录中存在无法处理的文件或链接 {name}。");
            }
            names.Add(name);
        }

        if (names.Count == 0 || names.Sum(name => new FileInfo(Path.Combine(directory, name)).Length) > MaxSize)
        {
            throw new InvalidDataException("程序目录大小不正确。");
        }
        return [.. names.Order(StringComparer.Ordinal)];
    }

    internal static void ClearInactive(string directory)
    {
        Directory.CreateDirectory(directory);
        CheckDirectory(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any())
        {
            foreach (string name in List(directory))
            {
                File.Delete(Path.Combine(directory, name));
            }
        }
    }

    internal static byte[] Digest(Stream input, CancellationToken token)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        int read;
        while ((read = input.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, read);
        }
        return hash.GetHashAndReset();
    }
}
