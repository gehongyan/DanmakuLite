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
        Grid layer = new()
        { Background = Brushes.Transparent };
        layer.Children.Add(new Border
        {
            Background = light
            ? Brushes.Black
            : Brushes.White,
            Margin = new Thickness(4)
        });
        layer.Measure(new Size(12, 12));
        layer.Arrange(new Rect(0, 0, 12, 12));
        byte[] row = RenderRow(layer, 1, light);

        Assert.True(row[6 * 4 + 3] > 180);
        Assert.Equal(light ? 0 : row[6 * 4 + 3], row[6 * 4 + 2]);
        Assert.True(row[3 * 4 + 3] > 128);
        Assert.Equal(light ? row[3 * 4 + 3] : 0, row[3 * 4 + 2]);
        Assert.Equal(0, row[1 * 4 + 3]);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ForegroundOpacityScalesInkOutlineAndTranslucentColorsTogether(bool light) => host.RunAsync(() =>
    {
        Grid layer = new()
        { Background = Brushes.Transparent };
        layer.Children.Add(new Border
        {
            Background = light
            ? Brushes.Black
            : Brushes.White,
            Margin = new Thickness(4)
        });
        layer.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(96, 62, 180, 142)),
            Width = 2,
            HorizontalAlignment = HorizontalAlignment.Right
        });
        layer.Measure(new Size(12, 12));
        layer.Arrange(new Rect(0, 0, 12, 12));
        byte[] full = RenderRow(layer, 1, light);
        Assert.Equal(255, full[6 * 4 + 3]);
        Assert.InRange(full[3 * 4 + 3], 220, 235);
        Assert.InRange(full[10 * 4 + 3], 90, 100);

        ReadOnlySpan<double> opacities = [0.47, 0.15, 0.05, 1.0];
        foreach (double opacity in opacities)
        {
            byte[] row = RenderRow(layer, opacity, light);
            // 预乘颜色和透明度必须一起缩放，避免低不透明度下残留黑边或白边。
            for (int i = 0; i < row.Length; i++)
            {
                Assert.InRange(Math.Abs(row[i] - full[i] * opacity), 0, 2);
            }
        }
    });

    private static byte[] RenderRow(Grid layer, double opacity, bool light)
    {
        TextContrastEffect.Apply(layer, true, opacity, light);
        RenderTargetBitmap image = new(12, 12, 96, 96, PixelFormats.Pbgra32);
        image.Render(layer);
        byte[] row = new byte[12 * 4];
        image.CopyPixels(new Int32Rect(0, 6, 12, 1), row, row.Length, 0);
        return row;
    }
}
