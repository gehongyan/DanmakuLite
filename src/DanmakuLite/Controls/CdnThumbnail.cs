using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace DanmakuLite.Controls;

/// <summary>为可复用的图片控件按需加载并缓存缩略图。</summary>
public abstract class CdnThumbnail : FrameworkElement
{
    /// <summary>标识 <see cref="Url"/> 依赖属性。</summary>
    public static readonly DependencyProperty UrlProperty = DependencyProperty.Register(
        nameof(Url), typeof(string), typeof(CdnThumbnail),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, OnSourceChanged));

    private const int MaxBytes = 2 * 1024 * 1024;
    private const int MaxEntries = 64;
    private protected const int ThumbnailSize = 96;
    private const int PreviewSize = 320;
    private static readonly SemaphoreSlim Slots = new(3, 3);
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(4),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });

    private static readonly Dictionary<(string Url, int Size), BitmapSource> Images = [];
    private static readonly Queue<(string Url, int Size)> ImageKeys = [];
    private static int _cachedPixels;

    private readonly Stretch _stretch;
    private readonly bool _upgradeHttp;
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

            return CachedThumbnail(uri);
        }
    }

    private protected virtual void OnThumbnailReady() { }

    private protected CdnThumbnail(Stretch stretch, bool upgradeHttp = false)
    {
        _stretch = stretch;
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

    internal static Uri? ParseUrl(string? value, bool upgradeHttp = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2048)
        {
            return null;
        }

        if (value.StartsWith("//", StringComparison.Ordinal))
        {
            value = "https:" + value;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
            || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.HostNameType != UriHostNameType.Dns)
        {
            return null;
        }

        if (!uri.IdnHost.EndsWith(".hdslb.com", StringComparison.OrdinalIgnoreCase)
            && !uri.IdnHost.EndsWith(".biliimg.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            return uri;
        }
        // 部分表情仍返回 HTTP 地址，只在通过 CDN 校验后升级，绝不发送明文请求。
        if (upgradeHttp && uri.Scheme == Uri.UriSchemeHttp)
        {
            return new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
        }

        return null;
    }

    private protected static BitmapSource? CachedThumbnail(Uri uri)
    {
        lock (Images)
        {
            return Images.GetValueOrDefault((uri.AbsoluteUri, ThumbnailSize));
        }
    }

    private protected virtual Task<BitmapSource?> GetImageAsync(Uri uri, CancellationToken token) =>
        LoadAsync(uri, ThumbnailSize, token);

    internal static Task<BitmapSource?> GetPreviewAsync(string? url, CancellationToken token) =>
        ParseUrl(url, upgradeHttp: true) is { } uri
            ? LoadAsync(uri, PreviewSize, token)
            : Task.FromResult<BitmapSource?>(null);

    private static async Task<BitmapSource?> LoadAsync(Uri uri, int size, CancellationToken token)
    {
        try
        {
            return await DownloadAsync(uri, size, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or IOException
            or NotSupportedException or FormatException or InvalidOperationException or ArgumentException
            or COMException or OverflowException)
        {
            // 下载或解码失败时保留文字，不记录图片地址。
            return null;
        }
    }

    internal static void CacheImage(Uri uri, int size, BitmapSource image)
    {
        (string AbsoluteUri, int size) key = (uri.AbsoluteUri, size);
        lock (Images)
        {
            if (!Images.TryAdd(key, image))
            {
                return;
            }

            ImageKeys.Enqueue(key);
            _cachedPixels += image.PixelWidth * image.PixelHeight;
            // 大图和缩略图分别缓存，共用原有的项数和像素预算。
            while (ImageKeys.Count > MaxEntries || _cachedPixels > MaxEntries * ThumbnailSize * ThumbnailSize)
            {
                (string Url, int Size) oldest = ImageKeys.Dequeue();
                BitmapSource removed = Images[oldest];
                _cachedPixels -= removed.PixelWidth * removed.PixelHeight;
                Images.Remove(oldest);
            }
        }
    }

    private static async Task<BitmapSource?> DownloadAsync(Uri uri, int size, CancellationToken token)
    {
        (string AbsoluteUri, int size) key = (uri.AbsoluteUri, size);
        lock (Images)
        {
            if (Images.TryGetValue(key, out BitmapSource? cached))
            {
                return cached;
            }
        }

        await Slots.WaitAsync(token).ConfigureAwait(false);
        try
        {
            lock (Images)
            {
                if (Images.TryGetValue(key, out BitmapSource? cached))
                {
                    return cached;
                }
            }

            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            CancellationToken ct = timeout.Token;
            using HttpResponseMessage response = await Client.GetAsync(
                uri,
                HttpCompletionOption.ResponseHeadersRead,
                ct)
                .ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK
                || response.Content.Headers.ContentLength is <= 0 or > MaxBytes
                || response.Content.Headers.ContentType?.MediaType?.StartsWith(
                    "image/",
                    StringComparison.OrdinalIgnoreCase) != true)
            {
                return null;
            }

            await response.Content.LoadIntoBufferAsync(MaxBytes, ct).ConfigureAwait(false);
            using Stream stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            // 网络读取同步完成时也不在 UI 线程解码，且整个解码过程都在流的有效期内。
            if (!Thread.CurrentThread.IsThreadPoolThread)
            {
                await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            }

            ct.ThrowIfCancellationRequested();
            BitmapSource? image = Decode(stream, size);
            if (image == null || ct.IsCancellationRequested)
            {
                return null;
            }

            CacheImage(uri, size, image);
            return image;
        }
        finally
        {
            Slots.Release();
        }
    }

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
