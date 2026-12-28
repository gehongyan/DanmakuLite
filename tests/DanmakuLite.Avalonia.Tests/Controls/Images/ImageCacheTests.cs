using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Tests.Controls.Images;

[Collection(nameof(UiCollection))]
public sealed class ImageCacheTests(UiHost ui)
{
    [Theory]
    [InlineData(1, 512)]
    [InlineData(320, 40)]
    public Task EvictionPreservesVisibleAndRecentlyUsedBitmaps(int side, int capacity) => ui.Run(() =>
    {
        int loads = 0;
        using ImageCache cache = new(false, (_, _, _, _) =>
        {
            loads++;
            return Task.FromResult<Bitmap?>(Create(side));
        });

        ImageHandle Acquire(int index) =>
            Assert.IsType<ImageHandle>(cache.Acquire(Source(index), static () => { }, preview: side == 320));

        using ImageHandle visible = Acquire(0);
        Bitmap? original = visible.Bitmap;
        Assert.NotNull(original);
        for (int index = 1; index < capacity; index++)
        {
            Acquire(index).Dispose();
        }

        Acquire(1).Dispose();
        Assert.Equal(capacity, loads);
        Acquire(capacity).Dispose();
        Acquire(1).Dispose();
        Assert.Equal(capacity + 1, loads);
        Acquire(2).Dispose();
        Assert.Equal(capacity + 2, loads);
        Assert.Same(original, visible.Bitmap);
    });

    [Fact]
    public Task ThumbnailAndPreviewUseDifferentSizesAndPassTheAvatarHint() => ui.Run(() =>
    {
        List<(int Size, bool Avatar)> requests = [];
        using ImageCache cache = new(false, (_, size, avatar, _) =>
        {
            requests.Add((size, avatar));
            return Task.FromResult<Bitmap?>(Create(1));
        });
        using ImageHandle? avatar = cache.Acquire(Source(1), static () => { }, avatar: true);
        using ImageHandle? preview = cache.Acquire(Source(1), static () => { }, preview: true);

        Assert.Equal([(96, true), (320, false)], requests);
        Assert.NotNull(avatar?.Bitmap);
        Assert.NotNull(preview?.Bitmap);
        Assert.NotSame(avatar.Bitmap, preview.Bitmap);
    });

    [Fact]
    public Task ClearingKeepsVisibleImagesUntilTheirLastHandleAndAllowsAnImmediateFreshLoad() => ui.Run(() =>
    {
        int loads = 0;
        using ImageCache cache = new(false, (_, _, _, _) => Task.FromResult<Bitmap?>(Create(++loads)));
        ImageHandle Acquire() => Assert.IsType<ImageHandle>(cache.Acquire(Source(1), static () => { }));
        using ImageHandle first = Acquire();
        using ImageHandle second = Acquire();
        Bitmap? original = first.Bitmap;
        Assert.NotNull(original);
        Assert.Same(original, second.Bitmap);

        cache.Clear();

        using ImageHandle current = Acquire();
        Assert.Equal(2, loads);
        Assert.NotSame(original, current.Bitmap);
        first.Dispose();
        Assert.Same(original, second.Bitmap);
        second.Dispose();
        Assert.Null(second.Bitmap);
        using ImageHandle another = Acquire();
        Assert.Same(current.Bitmap, another.Bitmap);
        Assert.Equal(2, loads);
    });

    [Fact]
    public Task MultipleSubscribersSharePendingDecodeAndOnlyInterestedControlsAreNotified() => ui.RunAsync(async () =>
    {
        TaskCompletionSource<Bitmap?> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource notified = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int loads = 0;
        int recycledUpdates = 0;
        CancellationToken shared = default;
        using ImageCache cache = new(false, (_, _, _, token) =>
        {
            shared = token;
            loads++;
            return pending.Task;
        });
        using ImageHandle? first = cache.Acquire(Source(1), () => recycledUpdates++);
        using ImageHandle? second = cache.Acquire(Source(1), () => notified.TrySetResult());
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(1, loads);
        first.Dispose();
        Assert.False(shared.IsCancellationRequested);

        Bitmap bitmap = Create(2);
        pending.SetResult(bitmap);
        await notified.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Same(bitmap, second.Bitmap);
        Assert.Equal(0, recycledUpdates);
        Assert.Equal(1, loads);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ClearOrFinalReleaseCancelsPendingWorkAndDoesNotReuseLateImages(bool clear) => ui.RunAsync(async () =>
    {
        TaskCompletionSource<Bitmap?> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken shared = default;
        int loads = 0;
        int staleUpdates = 0;
        using ImageCache cache = new(false, (_, _, _, token) =>
        {
            if (++loads == 1)
            {
                shared = token;
                return pending.Task;
            }
            return Task.FromResult<Bitmap?>(Create(2));
        });
        using ImageHandle? previous = cache.Acquire(Source(1), () => staleUpdates++);
        Assert.NotNull(previous);
        if (clear)
        {
            cache.Clear();
        }
        else
        {
            previous.Dispose();
        }
        Assert.True(shared.IsCancellationRequested);
        using ImageHandle? current = cache.Acquire(Source(1), static () => { });
        pending.SetResult(Create(1));
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        Assert.Null(previous.Bitmap);
        Assert.Equal(0, staleUpdates);
        Assert.Equal(new PixelSize(2, 2), current?.Bitmap?.PixelSize);
        using ImageHandle? next = cache.Acquire(Source(1), static () => { });
        Assert.Same(current?.Bitmap, next?.Bitmap);
        Assert.Equal(2, loads);
    });

    [Fact]
    public Task OfflineInvalidAndDisposedSourcesNeverLoadAndFailuresMayRetry() => ui.Run(() =>
    {
        int loads = 0;
        Task<Bitmap?> Fetch(Uri uri, int size, bool avatar, CancellationToken token) =>
            Task.FromResult<Bitmap?>(++loads == 1 ? null : Create(2));

        using ImageCache offline = new(true, Fetch);
        using ImageCache cache = new(false, Fetch);
        Assert.Null(offline.Acquire(Source(0), static () => { }));
        Assert.Null(cache.Acquire("https://example.invalid/test.png", static () => { }));
        using ImageHandle? failed = cache.Acquire(Source(0), static () => { });
        Assert.Null(failed?.Bitmap);
        using ImageHandle? second = cache.Acquire(Source(0), static () => { });
        Assert.Equal(new PixelSize(2, 2), second?.Bitmap?.PixelSize);
        cache.Dispose();
        Assert.Null(second?.Bitmap);
        Assert.Null(cache.Acquire(Source(0), static () => { }));
        Assert.Equal(2, loads);
    });

    private static string Source(int index) => $"https://i0.hdslb.com/test/memory-{index}.png";

    private static Bitmap Create(int side) =>
        new WriteableBitmap(new PixelSize(side, side), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
}
