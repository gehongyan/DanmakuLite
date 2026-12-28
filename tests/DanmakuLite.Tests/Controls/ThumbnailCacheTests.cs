using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Controls;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Tests.Controls;

public sealed class ThumbnailCacheTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(1, 32, 512)]
    [InlineData(320, 32, 40)]
    [InlineData(320, 64, 20)]
    public void EntryAndPixelLimitsEvictTheLeastRecentlyUsedImage(int side, int bits, int capacity)
    {
        ThumbnailCache cache = new();
        BitmapSource bitmap = Create(side, bits);
        for (int index = 0; index < capacity; index++)
        {
            cache.Store(Source(index), side, bitmap);
        }

        Assert.Same(bitmap, cache.Find(Source(1), side));
        Assert.Same(bitmap, cache.Find(Source(0), side));
        cache.Store(Source(capacity), side, bitmap);

        Assert.Null(cache.Find(Source(2), side));
        Assert.Same(bitmap, cache.Find(Source(0), side));
        Assert.Same(bitmap, cache.Find(Source(1), side));
        Assert.Same(bitmap, cache.Find(Source(capacity), side));
    }

    [Fact]
    public async Task ThumbnailAndPreviewAreIndependentAndCancelledHitsAreNotDelivered()
    {
        ThumbnailCache cache = new();
        Uri uri = Source(0);
        BitmapSource thumbnail = Create(16);
        BitmapSource preview = Create(32);
        cache.Store(uri, ImageCacheLimits.ThumbnailSize, thumbnail);
        cache.Store(uri, ImageCacheLimits.PreviewSize, preview);
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();

        Assert.Same(thumbnail, await cache.GetAsync(uri, ImageCacheLimits.ThumbnailSize, UnexpectedLoad, default));
        Assert.Same(preview, await cache.GetAsync(uri, ImageCacheLimits.PreviewSize, UnexpectedLoad, default));
        Assert.Null(await cache.GetAsync(uri, ImageCacheLimits.ThumbnailSize, UnexpectedLoad, cancelled.Token));
        Assert.Null(await cache.GetAsync(Source(1), ImageCacheLimits.ThumbnailSize, UnexpectedLoad, cancelled.Token));
    }

    [Fact]
    public async Task CancellingOneControlKeepsTheSharedDecodeAliveForOthers()
    {
        ThumbnailCache cache = new();
        Uri uri = Source(1);
        BitmapSource bitmap = Create(16);
        using CancellationTokenSource first = new();
        TaskCompletionSource<CancellationToken> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<BitmapSource?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<BitmapSource?> Load(Uri source, CancellationToken token)
        {
            Assert.Equal(uri, source);
            started.SetResult(token);
            return result.Task;
        }

        Task<BitmapSource?> leaving = cache.GetAsync(uri, 96, Load, first.Token);
        CancellationToken shared = await started.Task.WaitAsync(Timeout);
        Task<BitmapSource?> remaining = cache.GetAsync(uri, 96, UnexpectedLoad, default);
        first.Cancel();
        Assert.Null(await leaving.WaitAsync(Timeout));
        Assert.False(shared.IsCancellationRequested);
        result.SetResult(bitmap);
        Assert.Same(bitmap, await remaining.WaitAsync(Timeout));
        Assert.Same(bitmap, await cache.GetAsync(uri, 96, UnexpectedLoad, default));
    }

    [Fact]
    public async Task ClearingRemovesOldEntriesAndDiscardsLateDecodeBeforeReloading()
    {
        ThumbnailCache cache = new();
        Uri uri = Source(2);
        BitmapSource old = Create(16);
        BitmapSource replacement = Create(20);
        cache.Store(Source(0), 96, old);
        TaskCompletionSource<CancellationToken> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<BitmapSource?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<BitmapSource?> pending = cache.GetAsync(uri, 96, (_, token) =>
        {
            started.SetResult(token);
            return result.Task;
        }, default);
        CancellationToken shared = await started.Task.WaitAsync(Timeout);

        cache.Clear();

        Assert.True(shared.IsCancellationRequested);
        Assert.Null(cache.Find(Source(0), 96));
        result.SetResult(old);
        Assert.Null(await pending.WaitAsync(Timeout));
        Assert.Null(cache.Find(uri, 96));
        Assert.Same(replacement, await cache.GetAsync(uri, 96, (_, _) => Task.FromResult<BitmapSource?>(replacement),
            default));
        Assert.Same(replacement, cache.Find(uri, 96));
    }

    [Fact]
    public async Task AFailedLoadDoesNotBlockAFutureAttempt()
    {
        ThumbnailCache cache = new();
        Uri uri = Source(3);
        BitmapSource image = Create(16);
        Assert.Null(await cache.GetAsync(uri, 96, (_, _) => Task.FromResult<BitmapSource?>(null), default));
        Assert.Same(image, await cache.GetAsync(uri, 96, (_, _) => Task.FromResult<BitmapSource?>(image), default));
    }

    private static Uri Source(int index) => new($"https://i0.hdslb.com/test/memory-{index}.png");

    private static BitmapSource Create(int side, int bits = 32)
    {
        PixelFormat format = bits == 64 ? PixelFormats.Rgba64 : PixelFormats.Bgra32;
        int stride = side * format.BitsPerPixel / 8;
        BitmapSource bitmap = BitmapSource.Create(side, side, 96, 96, format, null, new byte[side * stride], stride);
        bitmap.Freeze();
        return bitmap;
    }

    private static Task<BitmapSource?> UnexpectedLoad(Uri uri, CancellationToken token) =>
        throw new InvalidOperationException("命中缓存或正在解码时不应重复加载。");
}
