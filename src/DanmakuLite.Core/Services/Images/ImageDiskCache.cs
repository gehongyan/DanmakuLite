using System.IO;

namespace DanmakuLite.Services.Images;

internal sealed class ImageDiskCache(
    string appFolder,
    long capacity = 128 * 1024 * 1024,
    int maxFiles = 4096)
{
    private readonly ImageCacheDirectory _directory = new(appFolder, capacity, maxFiles);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _generation;
    private long _misses;
    private long _hits;
    private long _lastSize = -1;
    private volatile bool _dirty = true;

    internal long Reads => Hits + Misses;
    internal long Misses => Volatile.Read(ref _misses);
    internal long Hits => Volatile.Read(ref _hits);
    internal long LastSize => Volatile.Read(ref _lastSize);
    internal bool NeedsInspection => _dirty;

    internal long Generation => Interlocked.Read(ref _generation);

    internal Task<long> GetSizeAsync(CancellationToken token) => InspectAsync(false, token);

    internal Task<long> ClearAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _generation);
        return InspectAsync(true, token);
    }

    private async Task<long> InspectAsync(bool clear, CancellationToken token)
    {
        // 目录扫描可能涉及数千个文件，即使信号量空闲也不能在设置页线程执行。
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            long size = _directory.Inspect(clear, token);
            Volatile.Write(ref _lastSize, size);
            _dirty = false;
            return size;
        }
        finally
        {
            _gate.Release();
        }
    }

    // 读写由共享请求在后台发起。磁盘不可用时保留网络加载和内存缓存。
    internal async Task<byte[]?> ReadAsync(ImageCacheKey key, long generation, CancellationToken token)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        bool hit = false;
        try
        {
            if (generation != Generation || !_directory.Open(create: false))
            {
                return null;
            }

            FileInfo file = new(Path.Combine(_directory.Folder, key.Name));
            if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return null;
            }

            DateTime now = DateTime.UtcNow;
            if (!ImageCacheKey.IsFresh(file, now))
            {
                _dirty = true;
                ImageCacheDirectory.TryDelete(file);
                return null;
            }

            await using FileStream input = new(file.FullName, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (input.Length is <= 0 or > CdnImages.MaxBytes)
            {
                return null;
            }

            byte[] bytes = new byte[input.Length];
            await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
            hit = true;
            return bytes;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            // 在读取结束时只增加一项，跨采样区间的请求只在完成的区间计入命中率。
            if (hit)
            {
                Interlocked.Increment(ref _hits);
            }
            else
            {
                Interlocked.Increment(ref _misses);
            }
            _gate.Release();
        }
    }

    internal async Task SaveAsync(ImageCacheKey key, byte[] bytes, long generation, CancellationToken token)
    {
        if (bytes.Length is 0 or > CdnImages.MaxBytes || generation != Generation)
        {
            return;
        }

        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (generation != Generation || !_directory.Open(create: true)
                || !_directory.Reserve(bytes.Length, DateTime.UtcNow, token))
            {
                return;
            }

            string target = Path.Combine(_directory.Folder, key.Name);
            FileInfo staging = new(Path.Combine(_directory.Folder, $"{Guid.NewGuid():N}.part"));
            bool committed = false;
            try
            {
                await using (FileStream output = new(staging.FullName, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 4096, FileOptions.Asynchronous))
                {
                    await output.WriteAsync(bytes, token).ConfigureAwait(false);
                }

                token.ThrowIfCancellationRequested();
                if (generation == Generation)
                {
                    File.Move(staging.FullName, target, overwrite: true);
                    _dirty = true;
                    committed = true;
                }
            }
            finally
            {
                if (!committed)
                {
                    ImageCacheDirectory.TryDelete(staging);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // 缓存写入失败不能影响已经解码的图片。
        }
        finally
        {
            _gate.Release();
        }
    }
}
