using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Controls;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Tests.Controls;

public class AvatarTests
{
    [Theory]
    [InlineData("https://i0.hdslb.com/avatar.png", "https://i0.hdslb.com/avatar.png")]
    [InlineData("//i1.biliimg.com/face.jpg", "https://i1.biliimg.com/face.jpg")]
    public void CdnAddressesUseHttps(string address, string expected)
    {
        Assert.Equal(expected, CdnThumbnail.ParseUrl(address)?.AbsoluteUri);
    }

    [Theory]
    [InlineData("http://i0.hdslb.com/avatar.png")]
    [InlineData("https://i0.hdslb.com.invalid/avatar.png")]
    [InlineData("https://fakebiliimg.com/avatar.png")]
    [InlineData("https://i0.hdslb.com@other.invalid/avatar.png")]
    [InlineData("https://user@i0.hdslb.com/avatar.png")]
    [InlineData("https://i0.hdslb.com:9000/avatar.png")]
    [InlineData("file:///image.png")]
    public void InvalidAvatarAddressesAreRejectedBeforeDownloading(string address)
    {
        Assert.Null(CdnThumbnail.ParseUrl(address));
    }

    [Theory]
    [InlineData("https://i0.hdslb.com/bfs/face/avatar.jpg", "jpg")]
    [InlineData("https://i1.biliimg.com/bfs/face/avatar.JPEG", "jpg")]
    [InlineData("https://i2.hdslb.com/bfs/face/transparent.png", "png")]
    [InlineData("https://i0.hdslb.com/bfs/face/transparent.webp", "png")]
    public void StandardFacesUseSmallCdnImagesWithTransparencyWhereNeeded(string url, string format) =>
        Assert.Equal($"{url}@96w_96h_1c.{format}", CdnImages.AvatarThumbnail(new Uri(url))?.AbsoluteUri);

    [Theory]
    [InlineData("https://i0.hdslb.com/bfs/face/avatar.png@48w_48h.png")]
    [InlineData("https://i0.hdslb.com/bfs/face/avatar.jpg?token=example")]
    [InlineData("https://i0.hdslb.com/bfs/live/icon.png")]
    [InlineData("https://i0.hdslb.com.invalid/bfs/face/avatar.jpg")]
    [InlineData("http://i0.hdslb.com/bfs/face/avatar.png")]
    public void ExistingTransformationsAndNonAvatarUrlsAreNotRewritten(string url) =>
        Assert.Null(CdnImages.AvatarThumbnail(new Uri(url)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SimultaneousRequestsShareTheSuccessfulThumbnailOrFallback(bool supported)
    {
        ThumbnailCache cache = new();
        Uri uri = new($"https://i0.hdslb.com/bfs/face/cache-{supported}.jpg");
        Uri? cropped = CdnImages.AvatarThumbnail(uri);
        Assert.NotNull(cropped);
        BitmapSource bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4);
        bitmap.Freeze();
        List<Uri> requests = [];
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<BitmapSource?> Fetch(Uri source, CancellationToken token)
        {
            requests.Add(source);
            await ready.Task.WaitAsync(token);
            if (!supported && source == cropped)
            {
                return null;
            }

            return bitmap;
        }

        Task<BitmapSource?> first = Avatar.LoadAvatarAsync(cache, uri, Fetch, default);
        Task<BitmapSource?> second = Avatar.LoadAvatarAsync(cache, uri, Fetch, default);
        ready.SetResult();
        Assert.Same(bitmap, await first);
        Assert.Same(bitmap, await second);
        Assert.Same(bitmap, await Avatar.LoadAvatarAsync(cache, uri, Fetch, default));
        Assert.Equal(supported ? new[] { cropped } : new[] { cropped, uri }, requests);
    }

    [Fact]
    public async Task CancellationDuringThumbnailRequestPreventsFallback()
    {
        using CancellationTokenSource cancellation = new();
        Uri uri = new("https://i0.hdslb.com/bfs/face/cancelled.png");
        BitmapSource? image = await Avatar.LoadAvatarAsync(new ThumbnailCache(), uri, (source, _) =>
        {
            Assert.Equal(CdnImages.AvatarThumbnail(uri), source);
            cancellation.Cancel();
            return Task.FromResult<BitmapSource?>(null);
        }, cancellation.Token);
        Assert.Null(image);
    }

    [Fact]
    public async Task ClearingDuringACropStopsFallbackEvenWhileTheControlIsStillVisible()
    {
        ThumbnailCache cache = new();
        Uri uri = new("https://i0.hdslb.com/bfs/face/clearing.png");
        using CancellationTokenSource control = new();
        TaskCompletionSource<CancellationToken> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<BitmapSource?> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<Uri> requests = [];
        Task<BitmapSource?> pending = Avatar.LoadAvatarAsync(cache, uri, (source, token) =>
        {
            requests.Add(source);
            started.TrySetResult(token);
            return response.Task;
        }, control.Token);
        CancellationToken shared = await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cache.Clear();
        response.SetResult(null);

        Assert.Null(await pending.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(control.IsCancellationRequested);
        Assert.True(shared.IsCancellationRequested);
        Assert.Equal(CdnImages.AvatarThumbnail(uri), Assert.Single(requests));
    }

    [Fact]
    public async Task OnlyTheRemainingControlUsesTheFallbackWhenTheFirstControlIsRecycled()
    {
        ThumbnailCache cache = new();
        Uri uri = new("https://i0.hdslb.com/bfs/face/recycled.png");
        Uri? cropped = CdnImages.AvatarThumbnail(uri);
        Assert.NotNull(cropped);
        BitmapSource bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4);
        bitmap.Freeze();
        using CancellationTokenSource control = new();
        TaskCompletionSource<BitmapSource?> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<Uri> requests = [];
        Task<BitmapSource?> Fetch(Uri source, CancellationToken token)
        {
            requests.Add(source);
            return source == cropped ? response.Task : Task.FromResult<BitmapSource?>(bitmap);
        }

        Task<BitmapSource?> first = Avatar.LoadAvatarAsync(cache, uri, Fetch, control.Token);
        Task<BitmapSource?> second = Avatar.LoadAvatarAsync(cache, uri, Fetch, default);
        control.Cancel();
        Assert.Null(await first.WaitAsync(TimeSpan.FromSeconds(10)));
        response.SetResult(null);
        Assert.Same(bitmap, await second.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal([cropped, uri], requests);
    }
}
