using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Controls;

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
        Assert.Equal($"{url}@96w_96h_1c.{format}", Avatar.CroppedSource(new Uri(url))?.AbsoluteUri);

    [Theory]
    [InlineData("https://i0.hdslb.com/bfs/face/avatar.png@48w_48h.png")]
    [InlineData("https://i0.hdslb.com/bfs/face/avatar.jpg?token=example")]
    [InlineData("https://i0.hdslb.com/bfs/live/icon.png")]
    [InlineData("https://i0.hdslb.com.invalid/bfs/face/avatar.jpg")]
    [InlineData("http://i0.hdslb.com/bfs/face/avatar.png")]
    public void ExistingTransformationsAndNonAvatarUrlsAreNotRewritten(string url) =>
        Assert.Null(Avatar.CroppedSource(new Uri(url)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SimultaneousRequestsShareTheSuccessfulThumbnailOrFallback(bool supported)
    {
        Uri uri = new($"https://i0.hdslb.com/bfs/face/cache-{supported}.jpg");
        Uri? cropped = Avatar.CroppedSource(uri);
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

            CdnThumbnail.CacheImage(source, 96, bitmap);
            return bitmap;
        }

        Task<BitmapSource?> first = Avatar.LoadAvatarAsync(uri, Fetch, default);
        Task<BitmapSource?> second = Avatar.LoadAvatarAsync(uri, Fetch, default);
        ready.SetResult();
        Assert.Same(bitmap, await first);
        Assert.Same(bitmap, await second);
        Assert.Same(bitmap, await Avatar.LoadAvatarAsync(uri, Fetch, default));
        Assert.Equal(supported ? new[] { cropped } : new[] { cropped, uri }, requests);
    }

    [Fact]
    public async Task CancellationDuringThumbnailRequestPreventsFallback()
    {
        using CancellationTokenSource cancellation = new();
        Uri uri = new("https://i0.hdslb.com/bfs/face/cancelled.png");
        BitmapSource? image = await Avatar.LoadAvatarAsync(uri, (source, _) =>
        {
            Assert.Equal(Avatar.CroppedSource(uri), source);
            cancellation.Cancel();
            return Task.FromResult<BitmapSource?>(null);
        }, cancellation.Token);
        Assert.Null(image);
    }
}
