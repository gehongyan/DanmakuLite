using Avalonia.Media.Imaging;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Services.Images;
using DanmakuLite.Tests.Shared;

namespace DanmakuLite.Desktop.Tests.Controls.Images;

[Collection(nameof(UiCollection))]
public sealed class GiftDecoderTests(UiHost ui)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task KeepsIndividualFrameDelaysAndColors(bool webp) => ui.Run(() =>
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
        input.Position = 0;
        using Bitmap? poster = ImageCache.Decode(input, 96);
        Assert.NotNull(poster);
        using var first = SkiaSharp.SKBitmap.Decode(Pixels(frames.At(0)));
        using var still = SkiaSharp.SKBitmap.Decode(Pixels(poster));
        Assert.Equal(first.GetPixel(0, 0), still.GetPixel(0, 0));
    });

    [Fact]
    public Task RejectsCorruptImagesAndSupportsCancellation() => ui.Run(() =>
    {
        using MemoryStream invalid = new("RIFF0000WEBP0000"u8.ToArray());
        Assert.Null(GiftDecoder.Decode(invalid, default));
        using MemoryStream input = GiftSamples.Open(true);
        Assert.Throws<OperationCanceledException>(() => GiftDecoder.Decode(input, new CancellationToken(true)));
    });

    [Fact]
    public Task CanSampleTheReferenceGiftWhenProvided() => ui.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("DANMAKU_TEST_WEBP") is not { Length: > 0 } path)
        {
            return;
        }

        using Stream input = File.OpenRead(path);
        using var frames = GiftDecoder.Decode(input, default);
        Assert.NotNull(frames);
        Assert.Equal(30, frames.Count);
        Assert.Equal(GiftFrames<Bitmap>.Edge, frames.At(0).PixelSize.Width);
        byte[] first = Pixels(frames.At(0));
        Assert.NotEqual(first, Pixels(frames.At(500)));
        input.Position = 0;
        using Bitmap? poster = ImageCache.Decode(input, 96);
        Assert.NotNull(poster);
        using var decoded = SkiaSharp.SKBitmap.Decode(first);
        Assert.Contains(decoded.Pixels, pixel => pixel.Alpha == 0);
        Assert.Contains(decoded.Pixels, pixel => pixel.Alpha == 255);
    });

    private static byte[] Pixels(Bitmap bitmap)
    {
        using MemoryStream stream = new();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }
}
