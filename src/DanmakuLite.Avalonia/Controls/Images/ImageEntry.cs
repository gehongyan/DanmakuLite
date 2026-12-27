using Avalonia.Media.Imaging;

namespace DanmakuLite.Desktop.Controls.Images;

internal sealed class ImageEntry(Uri uri, int size) : IDisposable
{
    private event Action? Updated;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;

    internal Uri Uri { get; } = uri;
    internal int Size { get; } = size;
    internal Bitmap? Bitmap { get; private set; }
    internal int Pixels => Bitmap is { } image ? image.PixelSize.Width * image.PixelSize.Height : 0;
    internal bool Active => Updated != null;
    internal DateTime? FailedAt { get; private set; }
    internal CancellationToken Token => _lifetime.Token;

    internal void Subscribe(Action callback) => Updated += callback;
    internal void Unsubscribe(Action callback) => Updated -= callback;

    internal void Complete(Bitmap? bitmap)
    {
        if (_disposed)
        {
            bitmap?.Dispose();
            return;
        }

        Bitmap = bitmap;
        if (bitmap == null)
        {
            FailedAt = DateTime.UtcNow;
        }
        Updated?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Updated = null;
        _lifetime.Cancel();
        _lifetime.Dispose();
        Bitmap?.Dispose();
        Bitmap = null;
    }
}
