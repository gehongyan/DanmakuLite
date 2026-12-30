using System.Runtime.InteropServices;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class InputThemeTests(UiHost ui)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task EmptyFieldKeepsTheHintClearOfTheCaretAndPreedit(bool bare) => ui.Run(() =>
    {
        TextBox field = new() { PlaceholderText = "搜索内容" };
        if (bare)
        {
            field.Classes.Add("bare");
        }
        using ThemeHost host = new(field);
        Assert.True(field.Focus());
        host.Window.UpdateLayout();
        TextPresenter presenter = Part<TextPresenter>(field, "PART_TextPresenter");
        TextBlock hint = Part<TextBlock>(field, "Placeholder");
        double origin = presenter.TranslatePoint(default, field)!.Value.X;
        Assert.InRange(hint.TranslatePoint(default, field)!.Value.X - origin, 2, 4);
        presenter.PreeditText = "sou";
        host.Window.UpdateLayout();
        Assert.False(hint.IsVisible);
        presenter.PreeditText = null;
        host.Window.UpdateLayout();
        Assert.True(hint.IsVisible);
    });

    [Fact]
    public Task PasswordFieldHidesThePlaceholderAndRetainsItsPresenterAcrossFocus() => ui.Run(() =>
    {
        TextBox field = new()
        {
            PlaceholderText = "输入内容",
            PasswordChar = '●',
            VerticalAlignment = VerticalAlignment.Center
        };
        using ThemeHost host = new(field);
        TextPresenter presenter = Part<TextPresenter>(field, "PART_TextPresenter");
        TextBlock placeholder = Part<TextBlock>(field, "Placeholder");
        Border border = Part<Border>(field, "Field");
        Assert.True(placeholder.IsVisible);
        Assert.Equal("输入内容", placeholder.Text);
        Assert.Equal(36, field.Bounds.Height);
        Assert.Equal(new CornerRadius(9), border.CornerRadius);
        Assert.Equal(Palette.Current.Line.Color, ColorOf(border.BorderBrush));
        Assert.True(field.Focus());
        host.Window.KeyTextInput("测试内容");
        host.Window.UpdateLayout();
        Assert.False(placeholder.IsVisible);
        Assert.Equal("测试内容", field.Text);
        Assert.Equal('●', presenter.PasswordChar);
        Assert.False(presenter.RevealPassword);
        Assert.Equal(Palette.Current.AccentLine.Color, ColorOf(border.BorderBrush));
        field.SelectAll();
        Assert.Equal(4, presenter.SelectionEnd - presenter.SelectionStart);
        field.Clear();
        Assert.True(placeholder.IsVisible);
        Assert.Same(presenter, Part<TextPresenter>(field, "PART_TextPresenter"));
    });

    [Fact]
    public Task SliderThumbAndRailRespondWithoutChangingTheHitBox() => ui.Run(() =>
    {
        Slider slider = new() { Minimum = 0, Maximum = 100, Value = 50, TickFrequency = 1 };
        using ThemeHost host = new(slider);
        Palette p = Palette.Current;
        Border rail = Part<Border>(slider, "Rail");
        Thumb grip = Part<Thumb>(slider, "Handle");
        Ellipse knob = Part<Ellipse>(grip, "Knob");
        Assert.Equal(new Size(15, 15), grip.Bounds.Size);
        Assert.Equal(4, rail.Bounds.Height);
        Point at = host.Hover(grip);
        Assert.Equal(p.Handle.Color, ColorOf(rail.Background));
        Assert.Equal(1.18, knob.RenderTransform!.Value.M11, 3);
        host.Window.MouseDown(at, MouseButton.Left);
        Assert.Equal(p.OnMint.Color, ColorOf(knob.Fill));
        Assert.Equal(0.92, knob.RenderTransform!.Value.M11, 3);
        Assert.Equal(p.AccentLine.Color, ColorOf(rail.Background));
        Point moved = at + new Point(36, 0);
        host.Window.MouseMove(moved, RawInputModifiers.LeftMouseButton);
        host.Window.MouseUp(moved, MouseButton.Left);
        host.Window.UpdateLayout();
        Assert.True(slider.Value > 50);
        Assert.Equal(Math.Round(slider.Value), slider.Value);
        Assert.Equal(p.Mint.Color, ColorOf(knob.Fill));
        Assert.Equal(new Size(15, 15), grip.Bounds.Size);
        Point start = new(30, at.Y);
        host.Window.MouseMove(start);
        host.Window.MouseDown(start, MouseButton.Left);
        host.Window.MouseUp(start, MouseButton.Left);
        Assert.InRange(slider.Value, 0, 18);
        slider.IsEnabled = false;
        Assert.Equal(p.Line.Color, ColorOf(rail.Background));
        Assert.Equal(0.45, slider.Opacity);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public Task HoveredSliderDrawsTheEntireCircleEvenAtTheEnds(int value) => ui.Run(() =>
    {
        Slider slider = new() { Minimum = 0, Maximum = 100, Value = value };
        Border root = new() { Child = slider, Padding = new Thickness(6), Background = Avalonia.Media.Brushes.Black };
        using ThemeHost host = new(root, 240, 40);
        Thumb handle = Part<Thumb>(slider, "Handle");
        Point center = host.Hover(handle);
        UiHost.Render(host.Window, $"slider-hover-{value}");
        using var frame = host.Window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using var buffer = frame.Lock();
        int x = (int)center.X;
        int y = (int)center.Y;
        int Green(int dx, int dy) =>
            Marshal.ReadByte(buffer.Address, (y + dy) * buffer.RowBytes + (x + dx) * 4 + 1);

        // 直径从 15 放大到 17.7。检查上下边缘、外侧端点和不在圆内的角。
        Assert.True(Green(0, -8) > 150 && Green(0, 8) > 150);
        Assert.True(Green(value == 0 ? -8 : 8, 0) > 150);
        Assert.True(Green(7, 7) < 64);
    });

    [Fact]
    public Task DraggingTheFivePixelScrollBarScrollsWithoutResizingTheViewport() => ui.Run(() =>
    {
        ScrollViewer scroll = new() { Content = new Border { Height = 650, Width = 80 } };
        using ThemeHost host = new(scroll, 230, 160);
        ScrollBar bar = Part<ScrollBar>(scroll, "PART_VerticalScrollBar");
        Thumb thumb = Part<Thumb>(bar, "Grip");
        Border handle = Part<Border>(thumb, "Handle");
        Size viewport = scroll.Viewport;
        Assert.Equal(5, bar.Bounds.Width);
        Assert.Equal(4, handle.Bounds.Width);
        Assert.Equal(Palette.Current.Handle.Color, ColorOf(handle.Background));
        Point at = host.Hover(thumb);
        Assert.Equal(Palette.Current.AccentLine.Color, ColorOf(handle.Background));
        Assert.Equal(0.82, handle.Opacity);
        host.Window.MouseDown(at, MouseButton.Left);
        Assert.Equal(1, handle.Opacity);
        Assert.Equal(1.25, handle.RenderTransform!.Value.M11, 3);
        Point moved = at + new Point(0, 35);
        host.Window.MouseMove(moved, RawInputModifiers.LeftMouseButton);
        host.Window.MouseUp(moved, MouseButton.Left);
        host.Window.UpdateLayout();
        Assert.True(scroll.Offset.Y > 0);
        Assert.Equal(viewport, scroll.Viewport);
    });

    [Fact]
    public Task ModelListOpensWithSelectableRowsAndKeyboardNavigation() => ui.RunAsync(async () =>
    {
        ComboBox picker = new()
        {
            ItemsSource = new[] { "第一项", "第二项", "第三项" },
            SelectedIndex = 0,
            VerticalAlignment = VerticalAlignment.Center
        };
        using ThemeHost host = new(picker, 250, 140);
        Border arrow = Part<Border>(picker, "Arrow");
        Point at = host.Hover(arrow);
        Assert.Equal(Palette.Current.Input.Color, ColorOf(arrow.Background));
        host.Window.MouseDown(at, MouseButton.Left);
        host.Window.MouseUp(at, MouseButton.Left);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.True(picker.IsDropDownOpen);
        Assert.Equal(Palette.Current.AccentPanel.Color, ColorOf(arrow.Background));
        ComboBoxItem first = Assert.IsType<ComboBoxItem>(picker.ContainerFromIndex(0));
        Assert.Equal(Palette.Current.Mint.Color, ColorOf(first.Foreground));
        Assert.True(first.Bounds.Width > 100);
        Assert.True(first.Bounds.Height >= 25);
        host.Window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        host.Window.KeyReleaseQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        host.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        host.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.False(picker.IsDropDownOpen);
        Assert.Equal(1, picker.SelectedIndex);
    });
}
