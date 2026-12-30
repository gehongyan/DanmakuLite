using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Controls;
using DanmakuLite.Models.Settings;
using DanmakuLite.Tests.Views;
using DanmakuLite.Themes;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Tests.Themes;

[Collection(nameof(WpfCollection))]
public sealed class ToolTipThemeTests(WpfTestHost host)
{
    [Fact]
    public Task PlainTextWrapsWithoutTakingFocusOrClippingTheLastLine() => host.RunAsync(() =>
    {
        ToolTip tip = new() { Content = "发送弹幕 (Enter)" };
        Border frame = Layout(tip);
        Assert.Equal(new CornerRadius(6), frame.CornerRadius);
        Assert.Equal(new Thickness(8, 5, 8, 5), frame.Padding);
        Assert.Equal(new Thickness(1), frame.BorderThickness);
        Assert.False(tip.Focusable);
        Assert.False(tip.IsHitTestVisible);
        Assert.False(tip.HasDropShadow);
        Assert.Equal(12, tip.FontSize);
        Assert.True(tip.ActualWidth < tip.MaxWidth);
        double singleLine = tip.ActualHeight;

        string message = "当前登录账号的发言上限\n" + new string('码', 90);
        tip.Content = message;
        frame = Layout(tip);
        Assert.InRange(tip.ActualWidth, 1, 420);
        Assert.True(tip.ActualHeight > singleLine * 1.8);
        ContentPresenter presenter = Assert.IsType<ContentPresenter>(frame.Child);
        TextBlock label = Assert.IsType<TextBlock>(VisualTreeHelper.GetChild(presenter, 0));
        Assert.Equal(message, label.Text);
        Assert.Equal(TextWrapping.Wrap, label.TextWrapping);
        Assert.Equal(TextTrimming.None, label.TextTrimming);
        Assert.Equal(tip.Foreground, label.Foreground);
    });

    [Fact]
    public Task PopupTracksTheOwnersPaletteWhenLightAndCustomColorsChange() => host.RunTaskAsync(async () =>
    {
        Button button = new();
        Window owner = new()
        {
            Width = 180,
            Height = 80,
            Opacity = 0,
            ShowInTaskbar = false,
            ShowActivated = false,
            Content = button
        };
        ToolTip tip = new()
        {
            Content = "以账号进入并保持在线",
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            Opacity = 0
        };
        try
        {
            owner.Show();
            tip.IsOpen = true;
            await Dispatcher.Yield(DispatcherPriority.Background);
            VerifyPalette();
            ThemePalette.Apply(owner, true);
            await Dispatcher.Yield(DispatcherPriority.Background);
            VerifyPalette();
            ThemePalette.Apply(owner, true, new ThemeColors("#B6DBFF", "#194670"));
            await Dispatcher.Yield(DispatcherPriority.Background);
            VerifyPalette();
        }
        finally
        {
            tip.IsOpen = false;
            owner.Close();
        }

        void VerifyPalette()
        {
            Border frame = Assert.IsType<Border>(tip.Template.FindName("Frame", tip));
            Assert.Equal(button.FindResource("Panel"), frame.Background);
            Assert.Equal(button.FindResource("FrameLine"), frame.BorderBrush);
            Assert.Equal(button.FindResource("Ink"), tip.Foreground);
        }
    });

    [Fact]
    public Task RichContentPreservesCaptionDetailsAndEmoticonPreviewSpacing() => host.RunAsync(() =>
    {
        CaptionStrip strip = new();
        strip.CaptionDetails.Text = "当前字幕";
        ToolTip caption = Assert.IsType<ToolTip>(strip.Viewport.ToolTip);
        Border frame = Layout(caption);
        Assert.Equal(PlacementMode.Top, caption.Placement);
        Assert.Same(caption.Content, Assert.IsType<ContentPresenter>(frame.Child).Content);
        Assert.Contains(strip.CaptionDetails, Assert.IsType<StackPanel>(caption.Content).Children.Cast<UIElement>());

        StackPanel preview = new();
        EmoticonPreview image = new() { Content = preview };
        Border imageFrame = Layout(image);
        Assert.Same(preview, Assert.IsType<ContentPresenter>(imageFrame.Child).Content);
        Assert.Equal(new Thickness(0), imageFrame.BorderThickness);
        Assert.Equal(new Thickness(8), imageFrame.Padding);
        Assert.Equal(PlacementMode.Top, image.Placement);
    });

    private static Border Layout(ToolTip tip)
    {
        tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        tip.Arrange(new Rect(tip.DesiredSize));
        tip.UpdateLayout();
        return Assert.IsType<Border>(tip.Template.FindName("Frame", tip));
    }
}
