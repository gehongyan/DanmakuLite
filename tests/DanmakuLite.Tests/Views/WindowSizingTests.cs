using System.Windows;
using DanmakuLite.Models;
using DanmakuLite.Shell;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class WindowSizingTests(WpfTestHost host)
{
    [Fact]
    public Task CaptionAndStripHeightsNeverBecomeNormalWindowPreferences() => host.RunAsync(() =>
    {
        AppSettings settings = new() { Width = 360, Height = 190 };
        Window window = new();
        try
        {
            WindowSizing sizing = new(window, settings);
            CaptionLayout layout = new(false, true, true, false);
            ReadOnlySpan<double> stripHeights = [80, 224, 80, 54, 54];
            for (int cycle = 0; cycle < 24; cycle++)
            {
                sizing.SizeForPage(Screen.Chat, strip: false);
                Assert.Equal(190, window.Height);
                Assert.Equal(double.PositiveInfinity, window.MaxHeight);
                sizing.ResizeForCaptions(layout.MinimumHeight(true));
                Assert.Equal(308, window.Height);
                sizing.RememberResize(380, window.MinHeight);
                Assert.Equal(380, settings.Width);
                Assert.Equal(190, settings.Height);
                sizing.ResizeForCaptions(layout.MinimumHeight(false));
                Assert.Equal(190, window.Height);

                sizing.SizeForPage(Screen.Chat, strip: true);
                foreach (double height in stripHeights)
                {
                    sizing.ResizeStrip(height);
                    Assert.Equal(height, window.Height);
                    Assert.Equal(height, window.MinHeight);
                    Assert.Equal(height, window.MaxHeight);
                    Assert.False(sizing.Adjusting);
                }
            }

            sizing.SizeForPage(Screen.Chat, strip: false);
            sizing.RememberResize(null, 280);
            sizing.ResizeForCaptions(308);
            sizing.ResizeForCaptions(160);
            Assert.Equal(280, window.Height);
            Assert.Equal(380, window.Width);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task SettingsAndLoginPreserveTheFirstStripUntilReturnOrReset() => host.RunAsync(() =>
    {
        AppSettings settings = new() { Width = 390, Height = 205 };
        Window window = new() { Left = 50, Top = 75, Width = 310, Height = 54 };
        try
        {
            WindowSizing sizing = new(window, settings);
            sizing.ResizeStrip(54);
            Assert.True(sizing.CaptureForSettings(strip: true));
            sizing.SizeForPage(Screen.Settings, strip: false);
            Assert.True(window.Height > 54);
            Assert.True(sizing.IsTemporary(Screen.Login));
            sizing.SizeForPage(Screen.Login, strip: false);
            Assert.False(sizing.CaptureForSettings(strip: false));
            Assert.True(sizing.FromStrip);
            Assert.False(sizing.IsTemporary(Screen.Chat));

            sizing.SizeForPage(Screen.Chat, strip: true);
            sizing.ResizeStrip(80);
            Assert.Equal(310, window.Width);
            sizing.RestoreOrigin();
            Assert.False(sizing.HasOrigin);
            Assert.Equal(390, settings.Width);
            Assert.Equal(205, settings.Height);

            Assert.True(sizing.CaptureForSettings(strip: true));
            sizing.Reset();
            Assert.False(sizing.HasOrigin);
            sizing.SizeForPage(Screen.Chat, strip: false);
            Assert.Equal(336, window.Width);
            Assert.Equal(448, window.Height);
        }
        finally
        {
            window.Close();
        }
    });
}
