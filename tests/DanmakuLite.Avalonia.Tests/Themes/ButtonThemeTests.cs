using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using DanmakuLite.Desktop.Controls;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class ButtonThemeTests(UiHost ui)
{
    [Theory]
    [InlineData("link", 29, 1)]
    [InlineData("primary", 35, 0.88)]
    [InlineData("icon", 30, 1)]
    [InlineData("soft", 29, 0.88)]
    public Task ButtonsKeepTheirInkAndOnlyFilledButtonsDimOnHover(string role, int height, double opacity) =>
        ui.Run(() =>
        {
            int clicks = 0;
            Button button = Ui.Button("设置", () => clicks++, role);
            button.HorizontalAlignment = HorizontalAlignment.Center;
            button.VerticalAlignment = VerticalAlignment.Center;
            using ThemeHost host = new(button);
            Palette palette = Palette.Current;
            Border body = Part<Border>(button, "Body");
            Color text = ColorOf(button.Foreground);
            Assert.Equal(height, button.Bounds.Height);
            Assert.Equal(new CornerRadius(8), body.CornerRadius);
            Assert.Equal(new Thickness(1), body.BorderThickness);
            Assert.Equal(1, body.Opacity);
            Color fill = role switch
            {
                "primary" => palette.Mint.Color,
                "soft" => palette.Input.Color,
                _ => Colors.Transparent
            };
            Assert.Equal(fill, ColorOf(body.Background));
            Point center = host.Hover(button);
            Assert.Equal(opacity, body.Opacity);
            Assert.Equal(palette.AccentLine.Color, ColorOf(body.BorderBrush));
            Assert.Equal(opacity == 1 ? palette.AccentPanel.Color : fill, ColorOf(body.Background));
            Assert.Equal(text, ColorOf(button.Foreground));
            host.Window.MouseDown(center, MouseButton.Left);
            Assert.Equal(0.8, body.Opacity);
            Assert.Equal(palette.Mint.Color, ColorOf(body.BorderBrush));
            Assert.Equal(0, clicks);
            host.Window.MouseUp(center, MouseButton.Left);
            Assert.Equal(1, clicks);
            host.Window.MouseMove(new Point(1, 1));
            Assert.Equal(1, body.Opacity);
            Assert.Equal(fill, ColorOf(body.Background));
            button.IsEnabled = false;
            Assert.Equal(0.54, body.Opacity);
            Assert.Equal(Colors.Transparent, ColorOf(body.BorderBrush));
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task CheckedSegmentKeepsItsFillWhileAnInactiveOneUsesThePressedBrush(bool active) => ui.Run(() =>
    {
        Button button = Ui.Button("深色", () => { }, "segment");
        button.Classes.Set("active", active);
        button.VerticalAlignment = VerticalAlignment.Center;
        using ThemeHost host = new(button);
        Palette p = Palette.Current;
        Border body = Part<Border>(button, "Body");
        Assert.Equal(active ? p.Mint.Color : Colors.Transparent, ColorOf(body.Background));
        Assert.Equal(active ? p.OnMint.Color : p.Muted.Color, ColorOf(button.Foreground));
        Point at = host.Hover(button);
        Assert.Equal(active ? p.Mint.Color : p.AccentPanel.Color, ColorOf(body.Background));
        Assert.Equal(active ? 0.88 : 1, body.Opacity);
        host.Window.MouseDown(at, MouseButton.Left);
        Assert.Equal(0.84, body.Opacity);
        Assert.Equal(active ? p.Mint.Color : p.PressedPanel.Color, ColorOf(body.Background));
        host.Window.MouseUp(at, MouseButton.Left);
        button.IsEnabled = false;
        Assert.Equal(0.48, body.Opacity);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task WholeSwitchRowIsClickableAndDotFeedbackDoesNotChangeLayout(bool light) => ui.Run(() =>
    {
        CheckBox box = new() { Content = "置顶", IsChecked = false, Margin = new Thickness(10, 0) };
        using ThemeHost host = new(box, light: light);
        Palette p = Palette.Current;
        Border track = Part<Border>(box, "Track");
        Ellipse dot = Part<Ellipse>(track, "Dot");
        Rect bounds = track.Bounds;
        Assert.Equal(new Size(34, 20), bounds.Size);
        Assert.Equal(new Size(14, 14), dot.Bounds.Size);
        Assert.Equal(Colors.White, ColorOf(dot.Fill));
        Assert.Equal(HorizontalAlignment.Left, dot.HorizontalAlignment);
        Assert.Equal(Color.Parse("#596D7D"), ColorOf(track.Background));
        Point at = host.Hover(box);
        Assert.Equal(p.Mint.Color, ColorOf(track.BorderBrush));
        Assert.Equal(1.14, dot.RenderTransform!.Value.M11, 3);
        host.Window.MouseDown(at, MouseButton.Left);
        Assert.Equal(p.Ink.Color, ColorOf(track.BorderBrush));
        Assert.Equal(0.8, dot.RenderTransform!.Value.M11, 3);
        host.Window.MouseUp(at, MouseButton.Left);
        host.Window.UpdateLayout();
        Assert.True(box.IsChecked);
        Assert.Equal(p.Mint.Color, ColorOf(track.Background));
        Assert.Equal(HorizontalAlignment.Right, dot.HorizontalAlignment);
        Assert.Equal(p.OnMint.Color, ColorOf(dot.Fill));
        Assert.Equal(bounds, track.Bounds);
        box.IsEnabled = false;
        Assert.Equal(0.45, box.Opacity);
        Assert.Equal(Colors.Transparent, ColorOf(track.BorderBrush));
    });

    [Fact]
    public Task DisabledReadActionKeepsItsContrast() => ui.Run(() =>
    {
        Button button = Ui.Button("一键已读", () => { }, "read-action");
        button.IsEnabled = false;
        using ThemeHost host = new(button);
        Assert.Equal(1, Part<Border>(button, "Body").Opacity);
        Assert.Equal(Palette.Current.InactiveRead.Color, ColorOf(button.Foreground));
        button.IsEnabled = true;
        Assert.Equal(Palette.Current.Mint.Color, ColorOf(button.Foreground));
    });
}
