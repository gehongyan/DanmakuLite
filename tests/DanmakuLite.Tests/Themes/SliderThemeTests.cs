using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DanmakuLite.Effects;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Themes;

[Collection(nameof(WpfCollection))]
public sealed class SliderThemeTests(WpfTestHost host)
{
    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public Task HoveredSliderDrawsTheEntireCircleEvenAtTheEnds(int value) => host.RunAsync(() =>
    {
        Slider slider = new() { Minimum = 0, Maximum = 100, Value = value };
        Border root = new()
        {
            Child = slider,
            Padding = new Thickness(6),
            Background = Brushes.Black,
            UseLayoutRounding = true
        };
        root.Measure(new Size(240, 40));
        root.Arrange(new Rect(0, 0, 240, 40));
        root.UpdateLayout();
        Track track = Assert.IsType<Track>(slider.Template.FindName("PART_Track", slider));
        Thumb handle = track.Thumb;
        Ellipse knob = Assert.IsType<Ellipse>(handle.Template.FindName("Knob", handle));
        Trigger hover = Assert.Single(handle.Template.Triggers.OfType<Trigger>(),
            trigger => trigger.Property == UIElement.IsMouseOverProperty);
        Setter scale = Assert.Single(hover.Setters.OfType<Setter>(),
            setter => setter.Property == Motion.FeedbackScaleProperty && setter.TargetName == knob.Name);
        Motion.SetFeedbackScale(knob, (double)scale.Value);
        root.UpdateLayout();
        Assert.Equal(new Size(15, 15), handle.RenderSize);
        Point center = handle.TranslatePoint(new Point(7.5, 7.5), root);
        RenderTargetBitmap frame = new(240, 40, 96, 96, PixelFormats.Pbgra32);
        frame.Render(root);
        byte[] pixels = new byte[17 * 17 * 4];
        frame.CopyPixels(new Int32Rect((int)center.X - 8, (int)center.Y - 8, 17, 17), pixels, 17 * 4, 0);
        int Green(int dx, int dy) => pixels[((dy + 8) * 17 + dx + 8) * 4 + 1];

        // 原来 15 像素的手柄外缘也应出现圆弧，原来方框的四角仍然是底色。
        Assert.True(Green(0, -8) > 150 && Green(0, 8) > 150);
        Assert.True(Green(value == 0 ? -8 : 8, 0) > 150);
        Assert.True(Green(7, 7) < 64);
    });
}
