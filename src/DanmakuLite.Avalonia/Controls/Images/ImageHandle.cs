using Avalonia.Media.Imaging;

namespace DanmakuLite.Desktop.Controls.Images;

// 回收行时解除通知。缓存超限时只释放已无人使用的位图。
internal sealed class ImageHandle(ImageCache cache, ImageEntry entry, Action changed) : IDisposable
{
    private bool _disposed;

    internal Bitmap? Bitmap => entry.Bitmap;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        entry.Unsubscribe(changed);
        cache.Trim();
    }
}
