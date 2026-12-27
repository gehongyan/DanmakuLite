using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Controls;
using DanmakuLite.Tests.Views;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class EmoticonPreviewTests(WpfTestHost host)
{
    [Fact]
    public Task OnlyEnabledImagesOfferAnOnDemandPreview() => host.RunAsync(() =>
    {
        EmoticonImage image = new()
        { Label = "[你好]", Url = "https://i0.hdslb.com/a.png" };
        Assert.Null(image.ToolTip);
        image.EnablePreview();
        EmoticonPreview tooltip = Assert.IsType<EmoticonPreview>(image.ToolTip);
        Assert.Null(tooltip.Content);
        Assert.False(tooltip.IsHitTestVisible);
        Assert.False(tooltip.Focusable);
        Assert.Equal((image.Label, image.Url), EmoticonPreview.Source(image));
    });

    [Fact]
    public Task RecycledButtonsUseTheCurrentNameAndImageOrPackageCover() => host.RunAsync(() =>
    {
        LiveEmoticon item = new("小熊", "打卡", "sample", "https://i0.hdslb.com/a.png",
            42, true, "https://i0.hdslb.com/cover.png");
        Button button = new()
        { DataContext = item };
        Assert.Equal((item.Name, item.Url), EmoticonPreview.Source(button));
        button.DataContext = Assert.Single(EmoticonPack.From([item]));
        Assert.Equal((item.Package, item.PackageCover), EmoticonPreview.Source(button));
    });

    [Theory]
    [InlineData(0, 0.05, false)]
    [InlineData(127, 0.72, true)]
    [InlineData(255, 1.0, false)]
    public Task PreviewsKeepThePaletteAndEnforceThePickerReadabilityThresholds(
        int alpha,
        double opacity,
        bool contrast) =>
        host.RunAsync(() =>
        {
            EmoticonPicker picker = new();
            SolidColorBrush background = new(Color.FromArgb((byte)alpha, 12, 34, 56));
            picker.ApplyAppearance(false, background, opacity, contrast);
            if (contrast)
            {
                picker.Measure(new Size(268, 400));
                picker.Arrange(new Rect(picker.DesiredSize));
                picker.UpdateLayout();
            }
            (Brush Background, double Opacity, bool HighContrast) preview = EmoticonPreview.Appearance(picker.Refresh);
            Assert.Equal(Color.FromArgb((byte)Math.Max(217, alpha), 12, 34, 56),
                Assert.IsType<SolidColorBrush>(preview.Background).Color);
            Assert.Equal(Math.Max(0.95, opacity), preview.Opacity);
            Assert.Equal(contrast, preview.HighContrast);
            Assert.Equal(alpha, background.Color.A);
        });

    [Theory]
    [InlineData(640, 320, 320, 160)]
    [InlineData(240, 480, 160, 320)]
    [InlineData(60, 30, 60, 30)]
    public Task PreviewDecodesMorePixelsFromTheOriginalAndPreservesAspectRatio(
        int width, int height, int expectedWidth, int expectedHeight) => host.RunAsync(() =>
    {
        using MemoryStream stream = new();
        WriteableBitmap source = new(width, height, 96, 96, PixelFormats.Bgra32, null);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(stream);
        stream.Position = 0;
        BitmapSource? thumbnail = CdnThumbnail.Decode(stream, 96);
        Assert.NotNull(thumbnail);
        stream.Position = 0;
        BitmapSource? preview = CdnThumbnail.Decode(stream, 320);
        Assert.NotNull(preview);
        Assert.Equal(Math.Min(96, Math.Max(width, height)), Math.Max(thumbnail.PixelWidth, thumbnail.PixelHeight));
        Assert.Equal((expectedWidth, expectedHeight), (preview.PixelWidth, preview.PixelHeight));
        Assert.True(preview.IsFrozen);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("file:///C:/preview.png")]
    [InlineData("https://i0.hdslb.com.example.invalid/bad.png")]
    public async Task UnsafeOrMissingSourcesLeaveOnlyTheCaption(string? url) =>
        Assert.Null(await CdnThumbnail.GetPreviewAsync(url, CancellationToken.None));
}
