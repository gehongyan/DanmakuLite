using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Controls;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Tests.Services.Images;

public sealed class CdnImageLoaderTests : IDisposable
{
    private static readonly Uri Picture = new("https://i0.hdslb.com/gift.png");
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DanmakuLite-Loader-");
    private readonly ManualClock _clock = new();
    private readonly ImageDiskCache _disk;

    public CdnImageLoaderTests() => _disk = new ImageDiskCache(_root.FullName);

    private static Task<string?> FetchAsync(CdnImageLoader loader, CancellationToken token = default) =>
        loader.FetchAsync(Picture, () => null, Decode, token);

    private static string? Decode(Stream stream) => stream.ReadByte() == 42 ? "image" : null;

    private static Task<HttpResponseMessage> Success() => Task.FromResult(ImageHandler.Image([42, 18]));

    [Fact]
    public async Task OriginalBytesWorkForBothThumbnailAndPreviewAfterRestart()
    {
        using MemoryStream png = new();
        WriteableBitmap bitmap = new(320, 160, 96, 96, PixelFormats.Bgra32, null);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(png);
        ImageHandler handler = new((_, _) => Task.FromResult(ImageHandler.Image(png.ToArray())));
        using HttpClient client = new(handler);

        CdnImageLoader first = new(client, _disk);
        BitmapSource? thumbnail = await first.FetchAsync(
            Picture, () => null, stream => CdnThumbnail.Decode(stream, 96), default);
        Assert.NotNull(thumbnail);
        Assert.Equal((96, 48), (thumbnail.PixelWidth, thumbnail.PixelHeight));
        Assert.Equal(png.Length, await _disk.GetSizeAsync(default));

        CdnImageLoader restarted = new(client, new ImageDiskCache(_root.FullName));
        BitmapSource? preview = await restarted.FetchAsync(
            Picture, () => null, stream => CdnThumbnail.Decode(stream, 320), default);
        Assert.NotNull(preview);
        Assert.Equal((320, 160), (preview.PixelWidth, preview.PixelHeight));
        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public async Task UnsafeSourcesAndMemoryHitsDoNotConsultNetworkOrDisk()
    {
        ImageHandler handler = new((_, _) => Success());
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);

        Assert.Null(await loader.FetchAsync(new Uri("https://i0.hdslb.com.invalid/"), () => null, Decode, default));
        Assert.Null(await loader.FetchAsync(new Uri("relative", UriKind.Relative), () => null, Decode, default));
        Assert.Equal("ready", await loader.FetchAsync(Picture, () => "ready", Decode, default));
        Assert.Null(await FetchAsync(loader, new CancellationToken(canceled: true)));
        Assert.Equal(0, handler.Count);
        Assert.Empty(_root.EnumerateFileSystemInfos());
    }

    [Fact]
    public async Task CorruptDiskImageIsReplacedFromOneGoodNetworkResponse()
    {
        ImageCacheKey key = new(Picture, false);
        await _disk.SaveAsync(key, [1, 2, 3], _disk.Generation, default);
        ImageHandler handler = new((_, _) => Success());
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);
        Assert.Equal("image", await FetchAsync(loader));
        Assert.Equal("image", await FetchAsync(loader));
        Assert.Equal(1, handler.Count);
        Assert.Equal(new byte[] { 42, 18 }, await _disk.ReadAsync(key, _disk.Generation, default));
    }

    [Theory]
    [InlineData("no-store")]
    [InlineData("private")]
    [InlineData("no-cache")]
    [InlineData("max-age=0")]
    public async Task NonReusableResponsesCanBeShownButAreNotPersisted(string directive)
    {
        ImageHandler handler = new((_, _) =>
        {
            HttpResponseMessage image = ImageHandler.Image([42]);
            image.Headers.Add("Cache-Control", directive);
            return Task.FromResult(image);
        });
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);
        Assert.Equal("image", await FetchAsync(loader));
        Assert.Equal(0, await _disk.GetSizeAsync(default));
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(0, false)]
    [InlineData(CdnImages.MaxBytes + 1, false)]
    public async Task UnknownLengthRepliesAreStillBounded(int length, bool accepted)
    {
        ImageHandler handler = new((_, _) =>
        {
            byte[] bytes = new byte[length];
            if (bytes.Length > 0)
            {
                bytes[0] = 42;
            }

            HttpResponseMessage response = ImageHandler.Image(bytes);
            response.Content.Headers.ContentLength = null;
            return Task.FromResult(response);
        });
        using HttpClient client = new(handler);
        Assert.Equal(accepted ? "image" : null, await FetchAsync(new CdnImageLoader(client, _disk)));
        Assert.Equal(accepted ? length : 0, await _disk.GetSizeAsync(default));
    }

    [Theory]
    [InlineData("too-large")]
    [InlineData("wrong-size")]
    [InlineData("bad-content")]
    [InlineData("bad-status")]
    [InlineData("bad-mime")]
    [InlineData("offline")]
    [InlineData("invalid-decoder")]
    public async Task FailuresDoNotPolluteDiskOrRetryOnEveryRow(string failure)
    {
        ImageHandler handler = new((number, _) =>
        {
            if (number != 1)
            {
                return Success();
            }
            if (failure == "offline")
            {
                throw new HttpRequestException("unavailable");
            }

            HttpResponseMessage image = ImageHandler.Image(failure == "bad-content" ? [0] : [42]);
            switch (failure)
            {
                case "too-large":
                    image.Content.Headers.ContentLength = CdnImages.MaxBytes + 1;
                    break;
                case "wrong-size":
                    image.Content.Headers.ContentLength = 2;
                    break;
                case "bad-status":
                    image.StatusCode = HttpStatusCode.NotFound;
                    break;
                case "bad-mime":
                    image.Content.Headers.ContentType = new("text/html");
                    break;
            }
            return Task.FromResult(image);
        });
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk, _clock);
        string? first = await loader.FetchAsync(Picture, () => null, stream =>
            failure == "invalid-decoder" ? throw new FormatException() : Decode(stream), default);
        Assert.Null(first);
        _clock.Advance(29_999);
        Assert.Null(await FetchAsync(loader));
        Assert.Equal(1, handler.Count);
        Assert.Equal(0, await _disk.GetSizeAsync(default));

        _clock.Advance(1);
        Assert.Equal("image", await FetchAsync(loader));
        Assert.Equal(2, handler.Count);
    }

    [Fact]
    public async Task UnusableDirectoryDoesNotPreventNetworkImages()
    {
        await File.WriteAllTextAsync(Path.Combine(_root.FullName, "ImageCache"), "unrelated file");
        ImageHandler handler = new((_, _) => Success());
        using HttpClient client = new(handler);
        Assert.Equal("image", await FetchAsync(new CdnImageLoader(client, _disk)));
        Assert.Equal("unrelated file", await File.ReadAllTextAsync(Path.Combine(_root.FullName, "ImageCache")));
    }

    [Fact]
    public async Task CancellationDuringDecodeDisposesNativeImageAndAllowsRetry()
    {
        ImageHandler handler = new((_, _) => Success());
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);
        using CancellationTokenSource cancellation = new();
        using MemoryStream image = new();

        Assert.Null(await loader.FetchAsync(Picture, () => null, _ =>
        {
            cancellation.Cancel();
            return image;
        }, cancellation.Token));
        Assert.False(image.CanRead);
        Assert.Equal(0, await _disk.GetSizeAsync(default));
        Assert.Equal("image", await FetchAsync(loader));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
