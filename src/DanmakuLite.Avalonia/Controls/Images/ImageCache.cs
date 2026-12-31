using Avalonia.Media.Imaging;
using DanmakuLite.Services.Images;
using SkiaSharp;

namespace DanmakuLite.Desktop.Controls.Images;

// 所有订阅与淘汰操作都在 UI 线程完成，图像下载和解码在后台进行。
internal sealed class ImageCache : IDisposable
{
    private readonly Dictionary<(Uri, int, bool), LinkedListNode<ImageEntry>> _entries = [];
    private readonly LinkedList<ImageEntry> _recency = [];
    private readonly Func<Uri, int, bool, CancellationToken, Task<Bitmap?>> _load;
    private readonly bool _offline;
    private long _bytes;
    private bool _disposed;

    internal long Bytes => Volatile.Read(ref _bytes);
    internal GiftAnimationCache<Bitmap> Animations { get; }

    internal ImageCache(bool offline,
        Func<Uri, int, bool, CancellationToken, Task<Bitmap?>>? load = null,
        Func<Uri, CancellationToken, Task<GiftFrames<Bitmap>?>>? loadAnimation = null)
    {
        _offline = offline;
        _load = load ?? FetchAsync;
        Animations = new(loadAnimation ?? FetchAnimationAsync);
        if (!offline)
        {
            CdnImages.CacheCleared += Clear;
        }
    }

    private static Task<GiftFrames<Bitmap>?> FetchAnimationAsync(Uri uri, CancellationToken token) =>
        CdnImages.FetchAsync(uri, static () => null, stream => GiftDecoder.Decode(stream, token), token);

    internal IImageHandle? AcquireInline(string? url, Action changed, Control? owner, string? animation,
        bool preview = false)
    {
        if (_disposed || _offline)
        {
            return null;
        }
        if (!preview && owner != null && CdnImages.ParseUrl(animation, upgradeHttp: true) is { } uri)
        {
            return new GiftImageHandle(this, owner, url, uri, changed);
        }

        return Acquire(url, changed, preview);
    }

    internal ImageHandle? Acquire(string? url, Action changed, bool preview = false, bool avatar = false)
    {
        if (_offline || _disposed || CdnImages.ParseUrl(url, upgradeHttp: true) is not { } uri)
        {
            return null;
        }

        int size = preview ? ImageCacheLimits.PreviewSize : ImageCacheLimits.ThumbnailSize;
        var key = (uri, size, avatar);
        if (_entries.TryGetValue(key, out LinkedListNode<ImageEntry>? node))
        {
            if (node != _recency.First)
            {
                _recency.Remove(node);
                _recency.AddFirst(node);
            }
            node.Value.Subscribe(changed);
            return new ImageHandle(this, node.Value, changed);
        }

        ImageEntry entry = new(key);
        entry.Subscribe(changed);
        node = _recency.AddFirst(entry);
        _entries.Add(key, node);
        _ = LoadAsync(node);
        Trim();
        return new ImageHandle(this, entry, changed);
    }

    private static Task<Bitmap?> FetchAsync(Uri uri, int size, bool avatar, CancellationToken token) =>
        CdnImages.FetchAsync(uri, static () => null, stream => Decode(stream, size), token, avatar);

    private async Task LoadAsync(LinkedListNode<ImageEntry> node)
    {
        ImageEntry entry = node.Value;
        CancellationToken token = entry.Token;
        (Uri uri, int size, bool avatar) = entry.Key;
        Bitmap? image = null;
        if (avatar && size == ImageCacheLimits.ThumbnailSize && CdnImages.AvatarThumbnail(uri) is { } thumbnail)
        {
            image = await _load(thumbnail, size, true, token);
        }

        // 缩略图与回退请求共用同一订阅，控件回收或清理缓存后不再请求原图。
        if (image == null && !token.IsCancellationRequested)
        {
            image = await _load(uri, size, avatar, token);
        }

        if (token.IsCancellationRequested)
        {
            image?.Dispose();
            return;
        }

        if (image == null)
        {
            // 失败重试的间隔统一由共享下载层管理。
            Remove(node);
            return;
        }

        long bytes = ImageCacheLimits.BitmapBytes(
            image.PixelSize.Width, image.PixelSize.Height, image.Format?.BitsPerPixel ?? 32);
        _bytes += bytes;
        entry.Complete(image, bytes);
        Trim();
    }

    internal static Bitmap? Decode(Stream stream, int size)
    {
        using SKData data = SKData.Create(stream);
        using SKCodec? codec = SKCodec.Create(data);
        if (codec == null)
        {
            return null;
        }
        int width = codec.Info.Width;
        int height = codec.Info.Height;
        if (width is <= 0 or > 4096 || height is <= 0 or > 4096 || width * height > 4_194_304)
        {
            return null;
        }
        using Stream encoded = data.AsStream();
        return width >= height
            ? Bitmap.DecodeToWidth(encoded, Math.Min(size, width))
            : Bitmap.DecodeToHeight(encoded, Math.Min(size, height));
    }

    internal void Release(ImageEntry entry, Action changed)
    {
        entry.Unsubscribe(changed);
        if (entry.Active)
        {
            return;
        }

        if (!_entries.TryGetValue(entry.Key, out LinkedListNode<ImageEntry>? node)
            || node.Value != entry)
        {
            // 清理后可能已有新的同名条目。旧位图由最后一个句柄释放。
            entry.Dispose();
        }
        else if (entry.Bitmap == null)
        {
            Remove(node);
        }
        else
        {
            Trim();
        }
    }

    private void Trim()
    {
        LinkedListNode<ImageEntry>? node = _recency.Last;
        while (node != null && (_entries.Count > ImageCacheLimits.MaximumEntries
            || _bytes > ImageCacheLimits.MaximumBytes))
        {
            LinkedListNode<ImageEntry>? older = node.Previous;
            if (!node.Value.Active)
            {
                Remove(node);
            }
            node = older;
        }
    }

    private void Remove(LinkedListNode<ImageEntry> node)
    {
        ImageEntry entry = node.Value;
        _entries.Remove(entry.Key);
        _recency.Remove(node);
        _bytes -= entry.Bytes;
        entry.Dispose();
    }

    internal void Clear()
    {
        Animations.Clear();
        foreach (ImageEntry entry in _recency)
        {
            if (_disposed || !entry.Active || entry.Bitmap == null)
            {
                entry.Dispose();
            }
        }
        _entries.Clear();
        _recency.Clear();
        _bytes = 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Animations.Dispose();
        if (!_offline)
        {
            CdnImages.CacheCleared -= Clear;
        }
        Clear();
    }
}
