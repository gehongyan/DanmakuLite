using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Effects;
using DanmakuLite.Tests.Views;
using DanmakuLite.Themes;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Themes;

[Collection(nameof(WpfCollection))]
public sealed class ThemePaletteTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false, 0, 5)]
    [InlineData(true, 0, 100)]
    [InlineData(false, 42, 75)]
    [InlineData(true, 92, 98)]
    [InlineData(true, 100, 15)]
    public Task PickerOpacityKeepsTheWindowFillSeparateFromItsControls(bool light, int fill, int ink) =>
        host.RunAsync(() =>
        {
            ChatView chat = new();
            Assert.True(chat.Composer.EmojiPopup.AllowsTransparency);
            EmoticonPicker picker = chat.Composer.EmojiPanel;
            picker.Visibility = Visibility.Visible;
            Color color = ThemePalette.Background(light);
            color.A = (byte)(fill * 255 / 100);
            SolidColorBrush brush = new(color);
            picker.ApplyAppearance(light, brush, ink / 100d, highContrast: false);
            Assert.Equal(color, brush.Color);
            Color applied = Assert.IsType<SolidColorBrush>(picker.Frame.Background).Color;
            Assert.Equal((color.R, color.G, color.B), (applied.R, applied.G, applied.B));
            Assert.Equal(Math.Max(217, (int)color.A), applied.A);
            Assert.Equal(1, picker.Opacity);
            Assert.Equal(Math.Max(0.95, ink / 100d), picker.ForegroundLayer.Opacity);
            picker.Measure(new Size(268, 400));
            picker.Arrange(new Rect(picker.DesiredSize));
            picker.UpdateLayout();
            RenderTargetBitmap image = new(268, (int)picker.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(picker);
            byte[] pixel = new byte[4];
            image.CopyPixels(new Int32Rect(100, 4, 1, 1), pixel, 4, 0);
            Assert.Equal(applied.A, pixel[3]);
            if (fill != 0)
            {
                return;
            }

            Point tab = picker.GeneralTab.TranslatePoint(new Point(8, 10), picker);
            image.CopyPixels(new Int32Rect((int)tab.X, (int)tab.Y, 1, 1), pixel, 4, 0);
            Assert.InRange(pixel[3], 252, 255);
        });

    [Fact]
    public Task PickerContrastAppliesOpacityOnceAndPreservesSearch() => host.RunAsync(() =>
    {
        EmoticonPicker picker = new();
        picker.Search.Text = "比心";
        picker.ApplyAppearance(false, Brushes.Transparent, 0.47, highContrast: true);
        Assert.Equal(1, picker.ForegroundLayer.Opacity);
        TextContrastEffect effect = Assert.IsType<TextContrastEffect>(picker.ForegroundLayer.Effect);
        Assert.Equal(0.95, effect.ForegroundOpacity);
        picker.ApplyAppearance(true, Brushes.White, 0.15, highContrast: false);
        Assert.Null(picker.ForegroundLayer.Effect);
        Assert.Equal(0.95, picker.ForegroundLayer.Opacity);
        Assert.Equal(Color.FromRgb(16, 27, 39), Assert.IsType<SolidColorBrush>(picker.Foreground).Color);
        Assert.Equal("比心", picker.Search.Text);
    });

    [Fact]
    public Task ChangingPaletteRecolorsExistingControlsWithoutLosingTheDraft() => host.RunAsync(() =>
    {
        ChatView chat = new();
        Grid root = new()
        { Children = { chat } };
        root.Measure(new Size(336, 388));
        root.Arrange(new Rect(0, 0, 336, 388));
        chat.Composer.Input.Text = "待发送";
        Brush original = chat.Composer.Input.Foreground;
        Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(original).Color);

        ThemePalette.Apply(root, light: true);
        Assert.Equal(Color.FromRgb(16, 27, 39), Assert.IsType<SolidColorBrush>(chat.Composer.Input.Foreground).Color);
        Assert.Same(root.FindResource("Ink"), chat.Feed.Foreground);
        Assert.Same(root.FindResource("Muted"), chat.EmptyHint.Foreground);
        Assert.Same(root.FindResource("Mint"), chat.Composer.Send.Background);
        Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(chat.Composer.SendIcon.Fill).Color);
        Assert.Equal(chat.Composer.SendIcon.Fill, chat.Composer.SentIcon.Stroke);

        ThemePalette.Apply(root, light: false);
        Assert.Same(original, chat.Composer.Input.Foreground);
        Assert.Same(root.FindResource("OnMint"), chat.Composer.SendIcon.Fill);
        Assert.Equal("待发送", chat.Draft);
    });

    [Fact]
    public Task ReapplyingTheSameModePreservesOtherResourcesAndOtherWindows() => host.RunAsync(() =>
    {
        Grid first = new();
        Grid second = new();
        ResourceDictionary custom = new()
        { ["Local"] = Brushes.Gray };
        first.Resources.MergedDictionaries.Add(custom);
        object dark = second.FindResource("Ink");

        ThemePalette.Apply(first, light: true);
        ThemePalette.Apply(first, light: true);
        Assert.Equal(2, first.Resources.MergedDictionaries.Count);
        Assert.NotSame(dark, first.FindResource("Ink"));
        Assert.Same(dark, second.FindResource("Ink"));
        Assert.True(ThemePalette.Background(true).R > ThemePalette.Background(false).R);

        ThemePalette.Apply(first, light: false);
        ThemePalette.Apply(first, light: false);
        Assert.Same(custom, Assert.Single(first.Resources.MergedDictionaries));
        Assert.Same(dark, first.FindResource("Ink"));
    });
}
