using Avalonia.Media.Imaging;
using DanmakuLite.Services.Images;
using SkiaSharp;

namespace DanmakuLite.Desktop.Controls.Images;

internal sealed class ImageCache(bool offline) : IDisposable
{
    private const int Capacity = 64;
    private const int ThumbnailSize = 96;
    private readonly Dictionary<(Uri, int), LinkedListNode<ImageEntry>> _entries = [];
    private readonly LinkedList<ImageEntry> _recency = new();
    private int _pixels;
    private bool _disposed;

    internal ImageHandle? Acquire(string? url, Action changed, bool preview = false)
    {
        if (offline || _disposed || CdnImages.ParseUrl(url, upgradeHttp: true) is not { } uri)
        {
            return null;
        }

        int size = preview ? 320 : ThumbnailSize;
        if (_entries.TryGetValue((uri, size), out LinkedListNode<ImageEntry>? node))
        {
            if (!node.Value.Active && node.Value.FailedAt is { } failed
                && DateTime.UtcNow - failed > TimeSpan.FromMinutes(1))
            {
                Remove(node);
            }
            else
            {
                _recency.Remove(node);
                _recency.AddFirst(node);
                node.Value.Subscribe(changed);
                return new ImageHandle(this, node.Value, changed);
            }
        }

        ImageEntry entry = new(uri, size);
        entry.Subscribe(changed);
        _entries.Add((uri, size), _recency.AddFirst(entry));
        _ = LoadAsync(entry);
        Trim();
        return new ImageHandle(this, entry, changed);
    }

    private async Task LoadAsync(ImageEntry entry)
    {
        CancellationToken token = entry.Token;
        Bitmap? image = await CdnImages.FetchAsync<Bitmap>(entry.Uri, static () => null,
            stream => Decode(stream, entry.Size), token);
        if (!token.IsCancellationRequested && image != null)
        {
            _pixels += image.PixelSize.Width * image.PixelSize.Height;
        }
        entry.Complete(image);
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

    internal void Trim()
    {
        LinkedListNode<ImageEntry>? node = _recency.Last;
        while (node != null && (_entries.Count > Capacity || _pixels > Capacity * ThumbnailSize * ThumbnailSize))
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
        _recency.Remove(node);
        ImageEntry entry = node.Value;
        _entries.Remove((entry.Uri, entry.Size));
        _pixels -= entry.Pixels;
        entry.Dispose();
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (ImageEntry entry in _recency)
        {
            entry.Dispose();
        }
        _entries.Clear();
        _recency.Clear();
        _pixels = 0;
    }
}
