using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DanmakuLite.Controls;
using DanmakuLite.Effects;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Images;
using DanmakuLite.Tests.Shared;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class GiftPlaybackTests(WpfTestHost host)
{
    [Fact]
    public Task PlaysOnScreenOnlyAndReusesFramesAcrossScrollAndModeChanges() => host.RunTaskAsync(async () =>
    {
        int loads = 0;
        using GiftAnimationCache<BitmapSource> cache = new((_, token) =>
        {
            loads++;
            using MemoryStream input = GiftSamples.Open(true);
            return Task.FromResult(GiftDecoder.Decode(input, token));
        });
        Uri uri = new("https://i0.hdslb.com/test/gift-animation-static.png");
        BitmapSource still = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null,
            new byte[] { 0, 255, 0, 255 }, 4);
        still.Freeze();
        CdnThumbnail.CacheImage(uri, ImageCacheLimits.ThumbnailSize, still);
        EmoticonImage image = new()
        {
            Url = uri.AbsoluteUri,
            Animations = cache,
            AnimationUrl = "https://i0.hdslb.com/test/gift-animation.webp",
            Width = 20,
            Height = 20
        };
        ScrollViewer scroll = new()
        {
            Content = new StackPanel { Children = { image, new Border { Height = 640 } } }
        };
        Window window = new()
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -18000,
            Top = -18000,
            Width = 220,
            Height = 120,
            Content = scroll
        };
        try
        {
            Motion.SetMode(window, AnimationMode.Off);
            window.Show();
            await Settle();
            Assert.Equal(0, loads);
            Assert.False(cache.Running);
            Assert.Equal(0x00FF00, Pixel());

            Motion.SetMode(window, AnimationMode.Always);
            await Settle();
            Assert.True(cache.Running);
            int first = Pixel();
            Assert.NotEqual(0x00FF00, first);
            for (int i = 0; i < 40 && Pixel() == first; i++)
            {
                await Task.Delay(25);
            }
            Assert.NotEqual(first, Pixel());

            scroll.ScrollToEnd();
            await Settle();
            Assert.False(cache.Running);
            scroll.ScrollToHome();
            await Settle();
            Assert.True(cache.Running);
            window.Hide();
            await Settle();
            Assert.False(cache.Running);
            window.Show();
            await Settle();
            Assert.True(cache.Running);

            Motion.SetMode(window, AnimationMode.Off);
            await Settle();
            Assert.False(cache.Running);
            Assert.Equal(0x00FF00, Pixel());
            Motion.SetMode(window, AnimationMode.Always);
            await Settle();
            Assert.True(cache.Running);
            image.AnimationUrl = null;
            await Settle();
            Assert.False(cache.Running);
            Assert.Equal(0x00FF00, Pixel());
            Assert.Equal(1, loads);
        }
        finally
        {
            window.Close();
        }

        async Task Settle()
        {
            window.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        int Pixel()
        {
            RenderTargetBitmap surface = new(20, 20, 96, 96, PixelFormats.Pbgra32);
            DrawingVisual canvas = new();
            using (DrawingContext context = canvas.RenderOpen())
            {
                context.DrawRectangle(new VisualBrush(image), null, new Rect(0, 0, 20, 20));
            }
            surface.Render(canvas);
            int[] pixels = new int[400];
            surface.CopyPixels(pixels, 80, 0);
            return pixels[210] & 0xFFFFFF;
        }
    });
}
