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
    internal long Bytes { get; private set; }
    internal bool Active => Updated != null;
    internal CancellationToken Token => _lifetime.Token;

    internal void Subscribe(Action callback) => Updated += callback;
    internal void Unsubscribe(Action callback) => Updated -= callback;

    internal void Complete(Bitmap bitmap, long bytes)
    {
        Bitmap = bitmap;
        Bytes = bytes;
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
