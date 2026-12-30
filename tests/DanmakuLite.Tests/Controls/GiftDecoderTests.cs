using System.IO;
using System.Windows.Media.Imaging;
using DanmakuLite.Controls;
using DanmakuLite.Services.Images;
using DanmakuLite.Tests.Shared;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class GiftDecoderTests(WpfTestHost host)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task KeepsIndividualFrameDelaysAndColors(bool webp) => host.RunAsync(() =>
    {
        using MemoryStream input = GiftSamples.Open(webp);
        using var frames = GiftDecoder.Decode(input, default);
        Assert.NotNull(frames);
        Assert.Equal(2, frames.Count);
        Assert.Same(frames.At(0), frames.At(99));
        Assert.NotSame(frames.At(0), frames.At(100));
        Assert.Same(frames.At(100), frames.At(299));
        Assert.Same(frames.At(0), frames.At(300));
        Assert.NotEqual(Pixels(frames.At(0)), Pixels(frames.At(100)));
        Assert.True(frames.At(0).IsFrozen);
        input.Position = 0;
        BitmapSource? poster = GiftDecoder.Poster(input, default);
        Assert.NotNull(poster);
        Assert.Equal(Pixels(frames.At(0)), Pixels(poster));
    });

    [Fact]
    public Task RejectsCorruptImagesAndSupportsCancellation() => host.RunAsync(() =>
    {
        using MemoryStream invalid = new("RIFF0000WEBP0000"u8.ToArray());
        Assert.Null(GiftDecoder.Decode(invalid, default));
        using MemoryStream input = GiftSamples.Open(true);
        Assert.Throws<OperationCanceledException>(() => GiftDecoder.Decode(input, new CancellationToken(true)));
    });

    [Fact]
    public Task CanSampleTheReferenceGiftWhenProvided() => host.RunAsync(() =>
    {
        if (Environment.GetEnvironmentVariable("DANMAKU_TEST_WEBP") is not { Length: > 0 } path)
        {
            return;
        }

        using Stream input = File.OpenRead(path);
        using var frames = GiftDecoder.Decode(input, default);
        Assert.NotNull(frames);
        Assert.Equal(30, frames.Count);
        Assert.Equal(GiftFrames<BitmapSource>.Edge, frames.At(0).PixelWidth);
        byte[] first = Pixels(frames.At(0));
        Assert.NotEqual(first, Pixels(frames.At(500)));
        input.Position = 0;
        BitmapSource? poster = GiftDecoder.Poster(input, default);
        Assert.NotNull(poster);
        Assert.Equal(first, Pixels(poster));
        Assert.Contains((byte)0, first.Where((_, index) => index % 4 == 3));
        Assert.Contains((byte)255, first.Where((_, index) => index % 4 == 3));
    });

    private static byte[] Pixels(BitmapSource bitmap)
    {
        byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return pixels;
    }
}
