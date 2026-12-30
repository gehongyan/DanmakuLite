using Avalonia.Media.Imaging;

namespace DanmakuLite.Desktop.Controls.Images;

internal interface IImageHandle : IDisposable
{
    Bitmap? Bitmap { get; }
}
