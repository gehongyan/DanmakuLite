using System.IO;
using System.Windows.Media.Imaging;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Controls;

/// <summary>为可复用的图片控件按需加载并缓存缩略图。</summary>
public abstract class CdnThumbnail : FrameworkElement
{
    /// <summary>标识 <see cref="Url"/> 依赖属性。</summary>
    public static readonly DependencyProperty UrlProperty = DependencyProperty.Register(
        nameof(Url), typeof(string), typeof(CdnThumbnail),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, OnSourceChanged));

    private protected const int ThumbnailSize = ImageCacheLimits.ThumbnailSize;
    private const int PreviewSize = ImageCacheLimits.PreviewSize;
    private protected static readonly ThumbnailCache Images = new();

    internal static long CachedBytes => Images.Bytes;

    static CdnThumbnail() => CdnImages.CacheCleared += Images.Clear;

    private readonly Stretch _stretch;
    private readonly bool _upgradeHttp;
    private readonly bool _highResolution;
    private CancellationTokenSource? _request;

    private protected ImageBrush? Thumbnail { get; private set; }
    internal Uri? SourceUri => ParseUrl(Url, _upgradeHttp);

    private protected ImageSource? ThumbnailSource
    {
        get
        {
            if (Thumbnail != null)
            {
                return Thumbnail.ImageSource;
            }

            if (SourceUri is not { } uri)
            {
                return null;
            }

            return Images.Find(uri, _highResolution ? PreviewSize : ThumbnailSize);
        }
    }

    private protected virtual void OnThumbnailReady() { }

    private protected virtual void OnThumbnailReset() { }

    private protected async void ReloadThumbnail()
    {
        Reset();
        await RefreshAsync();
    }

    private protected CdnThumbnail(Stretch stretch, bool upgradeHttp = false, bool highResolution = false)
    {
        _stretch = stretch;
        _highResolution = highResolution;
        _upgradeHttp = upgradeHttp;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, e) => OnSourceChanged(this, e);
    }

    /// <summary>待加载的图片地址，清空后释放当前图片引用。</summary>
    public string? Url
    {
        get => (string?)GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e) => await RefreshAsync();

    private void OnUnloaded(object sender, RoutedEventArgs e) => Reset();

    private static async void OnSourceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        CdnThumbnail control = (CdnThumbnail)sender;
        if (e.Property == UrlProperty || !control.IsVisible)
        {
            control.Reset();
        }

        await control.RefreshAsync();
    }

    private void Reset()
    {
        _request?.Cancel();
        _request = null;
        Thumbnail = null;
        OnThumbnailReset();
        InvalidateVisual();
    }

    private async Task RefreshAsync()
    {
        if (!IsLoaded || !IsVisible || Thumbnail != null || _request != null || SourceUri is not { } uri)
        {
            return;
        }

        using CancellationTokenSource request = new();
        _request = request;
        try
        {
            BitmapSource? bitmap = await GetImageAsync(uri, request.Token);
            // 列表项可以复用，迟到的响应不能覆盖新图片。
            if (_request != request || bitmap == null)
            {
                return;
            }

            Thumbnail = new ImageBrush(bitmap) { Stretch = _stretch };
            Thumbnail.Freeze();
            OnThumbnailReady();
            InvalidateVisual();
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
            }
        }
    }

    internal static Uri? ParseUrl(string? value, bool upgradeHttp = false) => CdnImages.ParseUrl(value, upgradeHttp);

    private protected virtual Task<BitmapSource?> GetImageAsync(Uri uri, CancellationToken token) =>
        _highResolution ? GetLargeAsync(uri, token)
            : Images.GetAsync(uri, ThumbnailSize, static (source, ct) => LoadAsync(source, ThumbnailSize, ct), token);

    internal static Task<BitmapSource?> GetPreviewAsync(string? url, CancellationToken token) =>
        ParseUrl(url, upgradeHttp: true) is { } uri ? GetLargeAsync(uri, token) : Task.FromResult<BitmapSource?>(null);

    private static Task<BitmapSource?> GetLargeAsync(Uri uri, CancellationToken token) =>
        Images.GetAsync(uri, PreviewSize, static (source, ct) => LoadAsync(source, PreviewSize, ct), token);

    private protected static Task<BitmapSource?> LoadAsync(
        Uri uri, int size, CancellationToken token, bool avatar = false) =>
        CdnImages.FetchAsync(uri, () => Images.Find(uri, size), stream => Decode(stream, size), token, avatar);

    internal static void CacheImage(Uri uri, int size, BitmapSource image) => Images.Store(uri, size, image);

    internal static BitmapSource? Decode(Stream stream, int size)
    {
        BitmapFrame frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation
            | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        int width = frame.PixelWidth;
        int height = frame.PixelHeight;
        if (width is <= 0 or > 4096 || height is <= 0 or > 4096 || width * height > 4_194_304)
        {
            return null;
        }

        stream.Position = 0;
        BitmapImage bitmap = new();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (width >= height)
        {
            bitmap.DecodePixelWidth = Math.Min(size, width);
        }
        else
        {
            bitmap.DecodePixelHeight = Math.Min(size, height);
        }

        bitmap.StreamSource = stream;
        bitmap.EndInit();

        // 只缓存解码后的像素，避免 BitmapImage 长期持有整段响应流。
        WriteableBitmap thumbnail = new(bitmap);
        thumbnail.Freeze();
        return thumbnail;
    }
}
