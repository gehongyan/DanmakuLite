using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Controls;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class EmoticonImageTests(WpfTestHost host)
{
    [Theory]
    [InlineData("http://i0.hdslb.com/bfs/live/icon.png", "https://i0.hdslb.com/bfs/live/icon.png")]
    [InlineData("http://i1.biliimg.com:80/icon.png?x=1", "https://i1.biliimg.com/icon.png?x=1")]
    [InlineData("//i2.hdslb.com/icon.gif", "https://i2.hdslb.com/icon.gif")]
    [InlineData("https://i0.hdslb.com/icon.png", "https://i0.hdslb.com/icon.png")]
    [InlineData("http://i1.hdslb.com.invalid/icon.png", null)]
    [InlineData("http://user@i0.hdslb.com/icon.png", null)]
    [InlineData("http://i2.biliimg.com:8000/icon.png", null)]
    [InlineData("file:///icon.png", null)]
    public Task OnlyEmoticonsUpgradeLegacyCdnUrls(string url, string? expected) => host.RunAsync(() =>
    {
        EmoticonImage image = new()
        { Url = url };
        Assert.Equal(expected, image.SourceUri?.AbsoluteUri);
        if (url.StartsWith("http://", StringComparison.Ordinal))
        {
            Assert.Null(new Avatar { Url = url }.SourceUri);
        }
    });

    [Fact]
    public Task MissingPictureFallsBackToTheCurrentLabel() => host.RunAsync(() =>
    {
        EmoticonImage image = new();
        int[] Render(string label)
        {
            image.Label = label;
            image.Measure(new Size(100, 100));
            Assert.Equal(new Size(36, 36), image.DesiredSize);
            image.Arrange(new Rect(image.DesiredSize));
            RenderTargetBitmap bitmap = new(36, 36, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(image);
            int[] pixels = new int[36 * 36];
            bitmap.CopyPixels(pixels, 36 * 4, 0);
            return pixels;
        }

        int[] first = Render("[干杯]");
        Assert.Contains(first, pixel => pixel != 0);
        Assert.NotEqual(first, Render("来了来了"));
    });
}
