using System.Windows.Media.Imaging;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Controls;

// WPF 会在可视区上下预留一段虚拟化缓存。预留行保持测量尺寸，但不解码或播放动画。
internal sealed class GiftPlayback : IDisposable
{
    internal static readonly GiftAnimationCache<BitmapSource> Shared = new((uri, token) =>
        CdnImages.FetchAsync(uri, static () => null, stream => GiftDecoder.Decode(stream, token), token));

    private readonly EmoticonImage _image;
    private readonly Action _reload;
    private readonly Window? _window;
    private readonly ScrollViewer? _scroll;
    private GiftTrack<BitmapSource>? _track;
    private bool _disposed;

    static GiftPlayback() => CdnImages.CacheCleared += Shared.Clear;

    internal GiftPlayback(EmoticonImage image, Action reload)
    {
        _image = image;
        _reload = reload;
        _image.SizeChanged += SizeChanged;
        _window = Window.GetWindow(image);
        if (_window != null)
        {
            _window.StateChanged += WindowChanged;
        }
        for (DependencyObject? current = image; current != null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is ScrollViewer scroll)
            {
                _scroll = scroll;
                scroll.ScrollChanged += Scrolled;
                break;
            }
        }
        Visible = IsInView();
    }

    internal bool Visible { get; }
    internal BitmapSource? Current => _track?.Current;

    internal async Task<BitmapSource?> LoadAsync(Uri uri, CancellationToken token)
    {
        _track = _image.Animations.Acquire(uri, _image.InvalidateVisual);
        if (_track == null)
        {
            return null;
        }

        try
        {
            await _track.Loaded.WaitAsync(token);
            return Current;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return null;
        }
    }

    private void SizeChanged(object sender, SizeChangedEventArgs e) => CheckViewport();
    private void Scrolled(object sender, ScrollChangedEventArgs e) => CheckViewport();
    private void WindowChanged(object? sender, EventArgs e) => CheckViewport();

    private void CheckViewport()
    {
        if (!_disposed && Visible != IsInView())
        {
            _reload();
        }
    }

    private bool IsInView()
    {
        if (_window?.WindowState == WindowState.Minimized || !_image.IsVisible)
        {
            return false;
        }
        if (_scroll == null || !_scroll.IsAncestorOf(_image))
        {
            return true;
        }

        Point origin = _image.TranslatePoint(default, _scroll);
        return origin.Y + _image.ActualHeight > 0 && origin.Y < _scroll.ActualHeight
            && origin.X + _image.ActualWidth > 0 && origin.X < _scroll.ActualWidth;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _image.SizeChanged -= SizeChanged;
        if (_scroll != null)
        {
            _scroll.ScrollChanged -= Scrolled;
        }
        if (_window != null)
        {
            _window.StateChanged -= WindowChanged;
        }
        if (_track != null)
        {
            _image.Animations.Release(_track, _image.InvalidateVisual);
            _track = null;
        }
    }
}
