using System.Runtime.InteropServices;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Views.Settings;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class ForegroundTests(UiHost ui)
{
    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public Task DefaultTextRendersTheSameGlyphsAsANativeTextBlock(double scale) => ui.Run(() =>
    {
        const string sample = "浮幕 · 文字 Ab9 😃，全角标点！";
        Border stage = new() { Background = Brushes.SlateGray, Padding = new Thickness(10) };
        using ThemeHost host = new(stage, 320, 64);
        host.Window.SetRenderScaling(scale);
        Assert.Equal(scale, host.Window.RenderScaling);
        stage.Child = new TextBlock { Text = sample };
        byte[] native = Pixels(host.Window);
        OverlayText label = new() { Text = sample };
        ForegroundContrast foreground = new(label);
        stage.Child = foreground;
        Assert.True(native.AsSpan().SequenceEqual(Pixels(host.Window)));
        Size size = label.DesiredSize;
        foreground.Apply(new AppSettings { HighContrast = true });
        byte[] outlined = Pixels(host.Window);
        Assert.False(native.AsSpan().SequenceEqual(outlined));
        Assert.True(native.AsSpan(0, 320 * 4).SequenceEqual(outlined.AsSpan(0, 320 * 4)));
        Assert.Equal(size, label.DesiredSize);
        foreground.Apply(new AppSettings { HighContrast = false });
        Assert.True(native.AsSpan().SequenceEqual(Pixels(host.Window)));
    });

    [Fact]
    public Task ActiveOutlineTracksMonitorScaleWithoutChangingTheFont() => ui.Run(() =>
    {
        OverlayText label = new()
        {
            Text = "浮幕 · 车站晴空 A123 😃",
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        ForegroundContrast foreground = new(label);
        Border stage = new() { Background = Brushes.Gray, Padding = new Thickness(10), Child = foreground };
        using ThemeHost host = new(stage, 256, 44);
        foreground.Apply(new AppSettings { HighContrast = true });
        foreach (double scale in new[] { 1.25, 1.5, 2, 1 })
        {
            host.Window.SetRenderScaling(scale);
            host.Window.UpdateLayout();
            TextOutline outline = Assert.IsType<TextOutline>(label.GetValue(ForegroundContrast.OutlineProperty));
            Assert.Equal(scale, outline.Scale);
            Assert.Equal(13, label.FontSize);
            Assert.Equal(TextRenderingMode.Antialias, TextOptions.GetTextRenderingMode(host.Window));
            Assert.Equal(TextHintingMode.Light, TextOptions.GetTextHintingMode(host.Window));
            UiHost.Render(host.Window, $"contrast-scale-{scale * 100:0}");
        }
    });

    [Fact]
    public Task InputOutlineKeepsNativeCompositionSelectionAndHorizontalScroll() => ui.Run(() =>
    {
        TextBox input = new() { MaxLines = 1, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        ForegroundContrast foreground = new(input);
        using ThemeHost host = new(foreground, 192, 48);
        Assert.True(input.Focus());
        host.Window.KeyTextInput("这是一段需要横向滚动的长草稿，标点、数字和 Emoji 😃。");
        TextPresenter presenter = ThemeHost.Part<TextPresenter>(input, "PART_TextPresenter");
        ScrollViewer scroll = ThemeHost.Part<ScrollViewer>(input, "PART_ScrollViewer");
        presenter.PreeditText = "danmu";
        AppSettings settings = new() { HighContrast = true };
        foreground.Apply(settings);
        UiHost.Render(host.Window, "contrast-input");
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width);
        Assert.Equal("danmu", presenter.PreeditText);
        Assert.Same(presenter, ThemeHost.Part<TextPresenter>(input, "PART_TextPresenter"));
        presenter.PreeditText = "";
        input.SelectAll();
        settings.HighContrast = false;
        foreground.Apply(settings);
        host.Window.UpdateLayout();
        Assert.Equal(input.Text, input.SelectedText);
        Assert.True(input.IsFocused);
        host.Window.KeyTextInput("第二句");
        Assert.Equal("第二句", input.Text);
    });

    [Fact]
    public Task ChatContrastDoesNotChangeMessageLayout() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.UpdateLayout();
            Size chatSize = window.Shell.Timeline.Bounds.Size;
            AppSettings settings = window.Context.Settings;
            settings.HighContrast = true;
            window.Shell.ApplySettings();
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            window.UpdateLayout();
            Assert.Equal(chatSize, window.Shell.Timeline.Bounds.Size);
            UiHost.Render(window, "contrast-chat");
            settings.Theme = WindowTheme.Light;
            settings.ForegroundOpacity = 72;
            settings.Opacity = 30;
            window.Shell.ApplySettings();
            window.UpdateLayout();
            UiHost.Render(window, "contrast-chat-light");
            ForegroundContrast foreground = Assert.Single(window.GetVisualDescendants().OfType<ForegroundContrast>());
            Assert.Equal(.72, foreground.OpacityMask?.Opacity);
            window.Shell.Navigate(Screen.Settings);
            window.UpdateLayout();
            Assert.Null(foreground.OpacityMask);
            Assert.Equal(1, foreground.Opacity);
            UiHost.Render(window, "contrast-settings");
        }
        finally
        {
            window.Close();
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ContrastFollowsTextAndPreservesFontOptions(bool light) => ui.Run(() =>
    {
        AppSettings settings = new() { HighContrast = true, ForegroundOpacity = 85 };
        ForegroundContrast foreground = new(Ui.Row("*,Auto,Auto",
            Ui.Text("弹幕 A12  表情 😃　欢迎到来", wrap: true),
            new ContrastSample(), Ui.Icon("\uE718", "置顶", () => { })));
        Border background = new()
        {
            Background = light ? Brushes.Black : Brushes.White,
            Padding = new Thickness(10),
            Child = foreground
        };
        using ThemeHost host = new(background, 340, 68, light);
        foreground.Apply(settings);
        host.Window.UpdateLayout();
        var labels = foreground.GetVisualDescendants().OfType<OverlayText>().ToArray();
        Assert.Equal(3, labels.Length);
        TextOutline outline = Assert.IsType<TextOutline>(foreground.GetValue(ForegroundContrast.OutlineProperty));
        Assert.Equal(light, outline.Light);
        Assert.All(labels, text => Assert.Same(outline, text.GetValue(ForegroundContrast.OutlineProperty)));
        Assert.Equal(1, foreground.Opacity);
        Assert.Equal(.85, foreground.OpacityMask?.Opacity);
        Assert.Equal(1, background.Opacity);
        Assert.Null(background.Effect);
        Assert.Equal(TextRenderingMode.Antialias, TextOptions.GetTextRenderingMode(host.Window));
        Assert.Equal(TextHintingMode.Light, TextOptions.GetTextHintingMode(host.Window));
        UiHost.Render(host.Window, light ? "contrast-light" : "contrast-dark");
        settings.HighContrast = false;
        foreground.Apply(settings);
        Assert.Equal(.85, foreground.Opacity);
        Assert.Null(foreground.OpacityMask);
        Assert.All(labels, text => Assert.Null(text.GetValue(ForegroundContrast.OutlineProperty)));
        foreground.Apply(settings, enabled: false);
        Assert.Equal(1, foreground.Opacity);
        Assert.Null(foreground.Effect);
    });

    private static byte[] Pixels(Window window)
    {
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using var locked = frame.Lock();
        byte[] bytes = new byte[locked.RowBytes * locked.Size.Height];
        Marshal.Copy(locked.Address, bytes, 0, bytes.Length);
        return bytes;
    }
}
