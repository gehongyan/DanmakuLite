using System.IO;

namespace DanmakuLite.Services.Images;

// 只识别本应用生成的文件。清理不递归，也不沿目录联接或文件链接操作。
internal sealed class ImageCacheDirectory(string appFolder, long capacity, int maxFiles)
{
    private long _available;
    private int _slots;
    private DateTime _lastScan;

    internal string Folder { get; } = Path.Combine(appFolder, "ImageCache");

    internal bool Open(bool create)
    {
        if (!Path.IsPathFullyQualified(appFolder))
        {
            throw new IOException("无法定位图片缓存目录。");
        }

        IsUsableDirectory(appFolder);
        if (IsUsableDirectory(Folder))
        {
            return true;
        }

        if (!create)
        {
            return false;
        }

        Directory.CreateDirectory(Folder);
        IsUsableDirectory(appFolder);
        return IsUsableDirectory(Folder);
    }

    private static bool IsUsableDirectory(string path)
    {
        DirectoryInfo directory = new(path);
        if (directory.Exists)
        {
            if (!directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }
        }
        else if (directory.LinkTarget == null && !File.Exists(path))
        {
            return false;
        }

        throw new IOException("图片缓存目录不可用。");
    }

    // 每个进程只做保守扣减。写满、清理后或长时间运行时再扫描，无需逐图扫描或维护磁盘索引。
    internal bool Reserve(int size, DateTime now, CancellationToken token)
    {
        if (size > capacity)
        {
            return false;
        }

        if (_available < size || _slots <= 0 || now - _lastScan >= TimeSpan.FromMinutes(15))
        {
            Recount(size, now, token);
        }

        if (_available < size || _slots <= 0)
        {
            return false;
        }

        _available -= size;
        _slots--;
        return true;
    }

    private void Recount(int size, DateTime now, CancellationToken token)
    {
        List<FileInfo> entries = [];
        long bytes = 0;
        foreach (FileInfo file in Files())
        {
            token.ThrowIfCancellationRequested();
            bool expired = file.Extension == ".part"
                ? now - file.LastWriteTimeUtc > TimeSpan.FromMinutes(5)
                : !ImageCacheKey.IsFresh(file, now);
            if (expired && TryDelete(file))
            {
                continue;
            }

            bytes += file.Length;
            entries.Add(file);
        }

        int count = entries.Count;
        if (bytes + size > capacity || count >= maxFiles)
        {
            // 批量腾出约一成空间，避免达到上限后每下载一张图片都重新扫描。
            foreach (FileInfo file in entries.OrderBy(f => f.LastAccessTimeUtc).ThenBy(f => f.LastWriteTimeUtc))
            {
                token.ThrowIfCancellationRequested();
                if (bytes + size <= capacity - capacity / 10 && count < maxFiles - maxFiles / 10)
                {
                    break;
                }

                long length = file.Length;
                if (file.Extension != ".part" && TryDelete(file))
                {
                    bytes -= length;
                    count--;
                }
            }
        }

        _available = capacity - bytes;
        _slots = maxFiles - count;
        _lastScan = now;
    }

    internal long Inspect(bool clear, CancellationToken token)
    {
        if (clear)
        {
            _slots = 0;
        }

        long bytes = 0;
        foreach (FileInfo file in Files())
        {
            token.ThrowIfCancellationRequested();
            if (!clear || !TryDelete(file))
            {
                bytes += file.Length;
            }
        }

        return bytes;
    }

    internal static bool TryDelete(FileInfo file)
    {
        try
        {
            file.Delete();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private IEnumerable<FileInfo> Files()
    {
        if (!Open(create: false))
        {
            yield break;
        }

        foreach (FileInfo file in new DirectoryInfo(Folder).EnumerateFiles())
        {
            if (!file.Attributes.HasFlag(FileAttributes.ReparsePoint) && IsCacheFile(file))
            {
                yield return file;
            }
        }
    }

    private static bool IsCacheFile(FileInfo file)
    {
        int length = file.Extension switch
        {
            ".face" or ".img" => 64,
            ".part" => 32,
            _ => 0
        };
        return length > 0 && file.Name.Length == length + file.Extension.Length
            && !file.Name.AsSpan(0, length).ContainsAnyExcept("0123456789abcdef");
    }
}
