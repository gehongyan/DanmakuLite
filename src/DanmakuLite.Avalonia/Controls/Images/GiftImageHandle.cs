using Avalonia.Media.Imaging;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Desktop.Controls.Images;

// 自绘消息与置顶缩略图共用同一播放器。只在有效视口中订阅帧变化。
internal sealed class GiftImageHandle : IImageHandle
{
    private readonly ImageCache _images;
    private readonly Control _owner;
    private readonly Window? _window;
    private readonly string? _url;
    private readonly Uri _animation;
    private readonly Action _changed;
    private GiftTrack<Bitmap>? _track;
    private ImageHandle? _still;
    private bool _visible;
    private bool _disposed;
    private bool _failed;

    internal GiftImageHandle(ImageCache images, Control owner, string? url, Uri animation, Action changed)
    {
        _images = images;
        _owner = owner;
        _url = url;
        _animation = animation;
        _changed = changed;
        _window = TopLevel.GetTopLevel(owner) as Window;
        if (_window != null)
        {
            _window.PropertyChanged += WindowChanged;
        }

        _owner.EffectiveViewportChanged += ViewportChanged;
        _owner.PropertyChanged += OwnerChanged;
    }

    public Bitmap? Bitmap => _track?.Current ?? _still?.Bitmap;

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty || e.Property == Visual.IsVisibleProperty)
        {
            Update();
        }
    }

    private void OwnerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Motion.EnabledProperty || e.Property == Visual.IsVisibleProperty)
        {
            Update();
        }
    }

    private void ViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        _visible = e.EffectiveViewport.Intersects(new Rect(_owner.Bounds.Size));
        Update();
    }

    private void Update()
    {
        if (_disposed)
        {
            return;
        }

        if (!_visible || !_owner.IsEffectivelyVisible || _window?.WindowState == WindowState.Minimized)
        {
            if (_track != null)
            {
                ReleaseTrack();
                _changed();
            }
            return;
        }

        if (Motion.Enabled(_owner) && !_failed)
        {
            if (_track != null)
            {
                return;
            }
            _track = _images.Animations.Acquire(_animation, _changed);
            if (_track != null)
            {
                _ = ReadyAsync(_track);
                return;
            }
        }

        ReleaseTrack();
        _still ??= _images.Acquire(_url, _changed);
        _changed();
    }

    private async Task ReadyAsync(GiftTrack<Bitmap> track)
    {
        bool loaded = await track.Loaded;
        if (track != _track || _disposed)
        {
            return;
        }
        if (!loaded)
        {
            _failed = true;
            Update();
            return;
        }
        _still?.Dispose();
        _still = null;
        _changed();
    }

    private void ReleaseTrack()
    {
        if (_track != null)
        {
            _images.Animations.Release(_track, _changed);
            _track = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _owner.EffectiveViewportChanged -= ViewportChanged;
        _owner.PropertyChanged -= OwnerChanged;
        if (_window != null)
        {
            _window.PropertyChanged -= WindowChanged;
        }
        ReleaseTrack();
        _still?.Dispose();
        _still = null;
    }
}
