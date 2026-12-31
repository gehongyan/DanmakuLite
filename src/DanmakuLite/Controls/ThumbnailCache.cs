using System.Windows.Media.Imaging;
using DanmakuLite.Services.Images;
using ImageKey = (string Url, int Size);

namespace DanmakuLite.Controls;

// 列表、标题栏和预览共用冻结位图。淘汰只释放缓存引用，正在显示的控件仍能继续绘制。
internal sealed class ThumbnailCache
{
    private readonly Lock _gate = new();
    private readonly Dictionary<ImageKey, (BitmapSource Image, LinkedListNode<ImageKey> Node, long Bytes)> _items = [];
    private readonly LinkedList<ImageKey> _recency = [];
    private readonly ImageRequests<ImageKey, BitmapSource> _requests = new();
    private long _bytes;
    private int _generation;

    internal long Bytes => Volatile.Read(ref _bytes);
    internal int Generation => Volatile.Read(ref _generation);

    internal BitmapSource? Find(Uri uri, int size)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue((uri.AbsoluteUri, size), out var entry))
            {
                return null;
            }

            if (entry.Node != _recency.First)
            {
                _recency.Remove(entry.Node);
                _recency.AddFirst(entry.Node);
            }
            return entry.Image;
        }
    }

    internal Task<BitmapSource?> GetAsync(
        Uri uri,
        int size,
        Func<Uri, CancellationToken, Task<BitmapSource?>> load,
        CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return Task.FromResult<BitmapSource?>(null);
        }

        return Find(uri, size) is { } image
            ? Task.FromResult<BitmapSource?>(image)
            : LoadAsync(uri, size, load, token);
    }

    private Task<BitmapSource?> LoadAsync(
        Uri uri,
        int size,
        Func<Uri, CancellationToken, Task<BitmapSource?>> load,
        CancellationToken token) =>
        _requests.RunAsync((uri.AbsoluteUri, size), async shared =>
        {
            // 另一控件可能已在首次查找和加入合并请求之间完成加载。
            if (Find(uri, size) is { } cached)
            {
                return cached;
            }

            BitmapSource? image = await load(uri, shared).ConfigureAwait(false);
            if (image != null)
            {
                Store(uri, size, image, shared);
            }
            return image;
        }, token);

    internal void Store(Uri uri, int size, BitmapSource image, CancellationToken token = default)
    {
        ImageKey key = (uri.AbsoluteUri, size);
        long bytes = ImageCacheLimits.BitmapBytes(image.PixelWidth, image.PixelHeight, image.Format.BitsPerPixel);
        lock (_gate)
        {
            if (token.IsCancellationRequested || bytes > ImageCacheLimits.MaximumBytes || _items.ContainsKey(key))
            {
                return;
            }

            _items.Add(key, (image, _recency.AddFirst(key), bytes));
            _bytes += bytes;
            while (_items.Count > ImageCacheLimits.MaximumEntries || _bytes > ImageCacheLimits.MaximumBytes)
            {
                ImageKey oldest = _recency.Last!.Value;
                _recency.RemoveLast();
                _items.Remove(oldest, out var removed);
                _bytes -= removed.Bytes;
            }
        }
    }

    internal void Clear()
    {
        // 先取消加载，已在解码的旧请求即使稍后完成也不能重新写入缓存。
        Interlocked.Increment(ref _generation);
        _requests.Clear();
        lock (_gate)
        {
            _items.Clear();
            _recency.Clear();
            _bytes = 0;
        }
    }
}
