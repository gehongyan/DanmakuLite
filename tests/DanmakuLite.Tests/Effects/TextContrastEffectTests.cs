using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Effects;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Effects;

[Collection(nameof(WpfCollection))]
public sealed class TextContrastEffectTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ContrastPreservesTransparentGapsAndOutlinesStrokesInBothThemes(bool light) => host.RunAsync(() =>
    {
        // 固定笔画位置，避免字体和抗锯齿差异。取中间一行，笔画占第 4 到 7 列（从 0 起）。
        var layer = new Grid { Background = Brushes.Transparent };
        layer.Children.Add(new Border { Background = light ? Brushes.Black : Brushes.White, Margin = new Thickness(4) });
        layer.Measure(new Size(12, 12));
        layer.Arrange(new Rect(0, 0, 12, 12));
        TextContrastEffect.Apply(layer, true, 0.15, light);
        var image = new RenderTargetBitmap(12, 12, 96, 96, PixelFormats.Pbgra32);
        image.Render(layer);
        var row = new byte[12 * 4];
        image.CopyPixels(new Int32Rect(0, 6, 12, 1), row, row.Length, 0);

        Assert.True(row[6 * 4 + 3] > 180);
        Assert.Equal(light ? 0 : row[6 * 4 + 3], row[6 * 4 + 2]);
        Assert.True(row[3 * 4 + 3] > 128);
        Assert.Equal(light ? row[3 * 4 + 3] : 0, row[3 * 4 + 2]);
        Assert.Equal(0, row[1 * 4 + 3]);
    });
}
