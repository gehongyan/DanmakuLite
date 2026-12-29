using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class HeaderRevealTests(UiHost ui)
{
    private const int Width = 240;
    private const int Height = 48;

    [Theory]
    [InlineData(6, 84)]
    [InlineData(8, 0)]
    public Task ClipAndFadeTravelTogetherWithoutChangingTheBackground(int count, int end) => ui.Run(() =>
    {
        Border title = new() { Width = 180, Background = Brushes.Red };
        ShortcutStrip actions = new(new Button());
        HeaderSurface header = new(title, new Border(), actions)
        {
            Background = new SolidColorBrush(Color.FromArgb(93, 22, 48, 72))
        };
        Button[] buttons = Enumerable.Range(0, count).Select(_ => new Button()).ToArray();
        actions.Configure(buttons, []);
        using ThemeHost host = new(header, Width, Height);
        Motion.Configure(host.Window, AnimationMode.Always);
        int[] before = Sample(header);
        int background = before[^1];
        Assert.Equal(93, background >>> 24);
        Rect anchor = buttons[^1].Bounds;
        Enter(host.Window, actions);
        host.Window.UpdateLayout();
        var clip = Assert.IsType<RectangleGeometry>(actions.Clip);
        var mask = Assert.IsType<LinearGradientBrush>(title.OpacityMask);
        var movement = Assert.IsType<TranslateTransform>(clip.Transform);
        Assert.Same(movement, mask.Transform);
        Assert.Equal(end, mask.EndPoint.Point.X);
        Assert.Equal(end > 0, title.IsHitTestVisible);
        Assert.Equal(actions.ExpandedWidth - actions.RestingWidth, movement.X);
        Assert.Equal(anchor, buttons[^1].Bounds);

        // 手动推进到确定的中间帧，采样图标上方，不依赖计时器或测试机帧率。
        foreach (int offset in new[] { 64, 42, 41, 32, 0 })
        {
            movement.X = offset;
            int[] pixels = Sample(header);
            int edge = end + offset;
            if (edge > 0)
            {
                Assert.Equal(255, pixels[edge - 32] >>> 24);
                Assert.InRange(pixels[edge - 14] >>> 24, 150, 200);
            }
            Assert.All(pixels[edge..], pixel => Assert.Equal(background, pixel));
        }
        Assert.True(actions.Collapse());
        host.Window.UpdateLayout();
        Assert.Null(actions.Clip);
        Assert.Null(title.OpacityMask);
        Assert.True(title.IsHitTestVisible);
        Assert.Equal(before, Sample(header));
    });

    [Fact]
    public Task RoomDetailsFollowTheEdgeAndSwitchingModesCancelsTheOldReveal() => ui.Run(() =>
    {
        Border title = new() { Width = 130 };
        Border details = new() { Tag = true };
        ShortcutStrip actions = new(new Button());
        HeaderSurface header = new(title, details, actions);
        Button hide = new();
        actions.Configure([hide], [.. Enumerable.Range(0, 10).Select(_ => new Button())]);
        using ThemeHost host = new(header, 540, Height);
        Motion.Configure(host.Window, AnimationMode.Always);
        Enter(host.Window, actions);
        host.Window.UpdateLayout();
        Assert.Null(title.OpacityMask);
        var mask = Assert.IsType<LinearGradientBrush>(details.OpacityMask);
        Assert.Equal(actions.Bounds.X - details.Bounds.X, mask.EndPoint.Point.X);
        Assert.Same(Assert.IsType<RectangleGeometry>(actions.Clip).Transform, mask.Transform);
        Assert.Equal(Height, actions.Bounds.Height);
        actions.Configure([hide], []);
        host.Window.UpdateLayout();
        Assert.False(actions.Expanded);
        Assert.Null(actions.Clip);
        Assert.Null(details.OpacityMask);
        Assert.True(details.IsHitTestVisible);
        Assert.Equal(540, actions.Bounds.Right);
        UiHost.Render(host.Window, "header-cancel-reveal");
        Assert.Null(details.OpacityMask);
    });

    private static void Enter(Window window, ShortcutStrip actions)
    {
        using Pointer pointer = new(0, PointerType.Mouse, true);
        actions.RaiseEvent(new PointerEventArgs(InputElement.PointerEnteredEvent, actions, pointer,
            window, new Point(window.Width - 12, Height / 2), 0, PointerPointProperties.None, KeyModifiers.None));
    }

    private static int[] Sample(HeaderSurface header)
    {
        using RenderTargetBitmap frame = new(new PixelSize(Width, Height));
        frame.Render(header);
        int[] row = new int[Width];
        GCHandle pinned = GCHandle.Alloc(row, GCHandleType.Pinned);
        try
        {
            const int bytes = Width * sizeof(int);
            frame.CopyPixels(new PixelRect(0, 4, Width, 1), pinned.AddrOfPinnedObject(), bytes, bytes);
        }
        finally
        {
            pinned.Free();
        }
        return row;
    }
}
