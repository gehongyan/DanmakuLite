using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DanmakuLite.Controls;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class EmoticonLayoutTests(WpfTestHost host)
{
    private static string Cache(int width, int height)
    {
        Uri uri = new($"https://i0.hdslb.com/test/inline-{width}-{height}.png");
        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null,
            new byte[width * height * 4], width * 4);
        bitmap.Freeze();
        CdnThumbnail.CacheImage(uri, 96, bitmap);
        return uri.AbsoluteUri;
    }

    [Theory]
    [InlineData(10, 10, 22)]
    [InlineData(44, 22, 44)]
    [InlineData(72, 22, 62)]
    public Task CachedInlineEmoticonKeepsItsFirstWidthAcrossLoadingAndRecycling(
        int width, int height, int expectedWidth) => host.RunAsync(() =>
    {
        // 虚拟列表会先测量再触发 Loaded。只复现单个表情的生命周期，避免旧实现卡死整个测试进程。
        EmoticonImage image = new()
        {
            Url = Cache(width, height),
            FitImageWidth = true,
            MaxWidth = 62,
            Height = 22,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Size available = new(100, 40);
        Size expected = new(expectedWidth, 22);
        image.Measure(available);
        Assert.Equal(expected, image.DesiredSize);

        using HwndSource source = new(new HwndSourceParameters("InlineEmoticon") { WindowStyle = 0 });
        Border panel = new()
        { Width = available.Width, Height = available.Height };
        source.RootVisual = panel;
        for (int pass = 0; pass < 2; pass++)
        {
            panel.Child = image;
            image.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Assert.True(image.IsLoaded);
            Assert.Equal(expected, image.DesiredSize);
            Assert.Equal(expected.Width, image.ActualWidth);
            image.InvalidateMeasure();
            image.Measure(available);
            Assert.Equal(expected, image.DesiredSize);

            panel.Child = null;
            image.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Assert.False(image.IsLoaded);
        }
    });

    [Fact]
    public Task ReplacingTheUrlBeforeLoadingRecomputesCachedWidth() => host.RunAsync(() =>
    {
        EmoticonImage image = new()
        { Url = Cache(44, 22), FitImageWidth = true, Height = 22 };
        Size available = new(100, 40);
        image.Measure(available);
        Assert.Equal(new Size(44, 22), image.DesiredSize);
        image.Url = Cache(10, 10);
        image.Measure(available);
        Assert.Equal(new Size(22, 22), image.DesiredSize);
    });
}
