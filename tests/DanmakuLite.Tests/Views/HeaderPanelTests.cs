using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;
using DanmakuLite.Views.Toolbar;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class HeaderPanelTests(WpfTestHost host)
{
    private static void Layout(HeaderPanel header, double width)
    {
        Size size = new(width, 48);
        header.Measure(size);
        header.Arrange(new Rect(size));
        header.UpdateLayout();
    }

    private static void Pointer(UIElement target, RoutedEvent action) =>
        target.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = action });

    [Fact]
    public Task RoomFadesOnlyWhileExpandedAndButtonsKeepTheirPositions() => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Header") { WindowStyle = 0 });
        Border room = new() { Width = 178, Background = Brushes.Transparent };
        ShortcutBar bar = new();
        RoomDetails details = new();
        HeaderPanel header = new() { Children = { room, details, bar } };
        source.RootVisual = header;
        ToolbarItem[] order = ToolbarItem.Defaults("主播");
        bar.Configure(order, Screen.Chat, 336);
        Layout(header, 317);

        Point covered = new(157, 24);
        Assert.Same(room, header.InputHitTest(covered));
        Pointer(room, Mouse.MouseEnterEvent);
        Assert.False(bar.IsExpanded);
        Assert.Null(room.OpacityMask);
        Assert.Null(bar.Background);
        Assert.True(room.ActualWidth < header.ActualWidth - bar.RestingWidth);
        Button hide = bar.Children.OfType<Button>().Single(button => button.Tag is ToolbarAction.Hide);
        Point anchor = hide.TranslatePoint(default, header);
        Size available = details.RenderSize;
        Size roomSize = room.RenderSize;

        Pointer(bar, Mouse.MouseEnterEvent);
        Assert.True(bar.IsExpanded);
        Assert.Same(Brushes.Transparent, bar.Background);
        LinearGradientBrush mask = Assert.IsType<LinearGradientBrush>(room.OpacityMask);
        Assert.Equal(BrushMappingMode.Absolute, mask.MappingMode);
        Assert.Equal(bar.TranslatePoint(default, header).X, mask.EndPoint.X, 4);
        if (bar.Clip is RectangleGeometry clip)
        {
            Assert.Same(clip.Transform, mask.Transform);
            Assert.Equal(bar.ActualWidth - bar.RestingWidth, clip.Bounds.Left, 4);
        }
        Assert.True(header.IsMeasureValid);
        Assert.True(room.IsArrangeValid);
        await Task.Delay(280);
        header.UpdateLayout();
        Assert.Null(bar.Clip);
        Assert.True(mask.Transform.Value.IsIdentity);
        Assert.Equal(anchor, hide.TranslatePoint(default, header));
        Assert.Equal(available, details.RenderSize);
        Assert.Equal(roomSize, room.RenderSize);
        DependencyObject hit = Assert.IsAssignableFrom<DependencyObject>(header.InputHitTest(covered));
        Assert.True(bar.IsAncestorOf(hit));
        Assert.False(WindowDrag.CanStart(header, hit));
        Assert.Same(room, header.InputHitTest(new Point(10, 24)));

        Assert.True(bar.Collapse());
        header.UpdateLayout();
        Assert.Null(room.OpacityMask);
        Assert.Null(bar.Background);
        Assert.Same(room, header.InputHitTest(covered));
        Assert.False(bar.Collapse());
    });

    [Fact]
    public Task RevealedActionsPreserveTheOriginalTranslucentBackground() => host.RunTaskAsync(async () =>
    {
        const int width = 317;
        Border room = new() { Width = 178, Background = Brushes.Red };
        ShortcutBar bar = new();
        HeaderPanel header = new()
        {
            Background = new SolidColorBrush(Color.FromArgb(93, 22, 48, 72)),
            Children = { room, new RoomDetails(), bar }
        };
        bar.Configure(ToolbarItem.Defaults("主播"), Screen.Chat, 336);
        VisualTreeHelper.SetRootDpi(header, new DpiScale(1, 1));
        Layout(header, width);

        // 在图标上方取一行像素，可以区分半透明原背景、渐变中的内容和不透明内容。
        int[] Sample()
        {
            header.UpdateLayout();
            RenderTargetBitmap image = new(width, 48, 96, 96, PixelFormats.Pbgra32);
            image.Render(header);
            int[] pixels = new int[width];
            image.CopyPixels(new Int32Rect(0, 4, width, 1), pixels, width * 4, 0);
            return pixels;
        }

        int[] before = Sample();
        int background = before[^1];
        Assert.Equal(93, background >>> 24);
        Pointer(bar, Mouse.MouseEnterEvent);
        if (bar.Clip != null)
        {
            await Task.Delay(300);
        }

        int[] expanded = Sample();
        int edge = (int)bar.TranslatePoint(default, header).X;
        Assert.Equal(255, expanded[edge - 36] >>> 24);
        Assert.InRange(expanded[edge - 14] >>> 24, 120, 225);
        Assert.All(expanded[edge..], pixel => Assert.Equal(background, pixel));
        bar.Collapse();
        Assert.Equal(before, Sample());
    });

    [Fact]
    public Task WideHeaderFadesOnlyTheRoomDetailsWithoutDimmingTheTitle() => host.RunAsync(() =>
    {
        Border title = new() { Width = 185 };
        RoomDetails details = new();
        details.SetRoom(new Room(101, 7, "模拟主播", "周末音乐会", true, null) { Area = "音乐" });
        ShortcutBar bar = new();
        HeaderPanel header = new() { Children = { title, details, bar } };
        ToolbarItem[] order = ToolbarItem.Defaults("观众").Select(item =>
            item.Action is ToolbarAction.Pause or ToolbarAction.Composer or ToolbarAction.MarkRead
                ? item with { Visibility = ToolbarVisibility.OnHover } : item).ToArray();
        bar.Configure(order, Screen.Chat, 540);
        Layout(header, 521);
        Assert.Equal(Visibility.Visible, details.Children[0].Visibility);
        Pointer(bar, Mouse.MouseEnterEvent);
        Assert.True(bar.IsExpanded);
        Assert.Null(title.OpacityMask);
        LinearGradientBrush mask = Assert.IsType<LinearGradientBrush>(details.OpacityMask);
        Assert.Equal(bar.TranslatePoint(default, details).X, mask.EndPoint.X, 4);

        Layout(header, 438);
        Assert.True(bar.IsExpanded);
        Assert.NotNull(title.OpacityMask);
        Assert.False(details.IsHitTestVisible);
        bar.Collapse();
        Assert.Null(title.OpacityMask);
        Assert.Null(details.OpacityMask);
        Assert.True(details.IsHitTestVisible);
    });

    [Fact]
    public Task FullyFadedRoomIsNotClickableAndReturnsAfterWidening() => host.RunAsync(() =>
    {
        Border title = new() { Width = 155, Background = Brushes.Red };
        RoomDetails details = new();
        ShortcutBar bar = new();
        HeaderPanel header = new() { Children = { title, details, bar } };
        ToolbarItem[] order = ToolbarItem.Defaults("主播").Select(item =>
            item with { Visibility = ToolbarVisibility.Visible }).ToArray();
        bar.Configure(order, Screen.Chat, 240);
        Layout(header, 221);
        Pointer(bar, Mouse.MouseEnterEvent);
        Assert.False(title.IsHitTestVisible);
        Assert.Equal(0, Assert.IsType<LinearGradientBrush>(title.OpacityMask).EndPoint.X);
        bar.Configure(order, Screen.Chat, 790);
        Layout(header, 771);
        Assert.False(bar.IsExpanded);
        Assert.True(title.IsHitTestVisible);
        Assert.Null(title.OpacityMask);
        Assert.Null(details.OpacityMask);
    });

    [Fact]
    public Task HoverOnlyActionsLeaveAReachableHintAndClosingCanBeCancelled() => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Hint") { WindowStyle = 0 });
        ShortcutBar bar = new();
        HeaderPanel header = new() { Children = { new Border { Width = 160 }, new RoomDetails(), bar } };
        source.RootVisual = header;
        bar.Configure([new ToolbarItem(ToolbarAction.Hide, ToolbarVisibility.OnHover)], Screen.Chat, 336);
        Layout(header, 317);
        Assert.Equal(ShortcutLayout.HintWidth, bar.RestingWidth);
        DependencyObject hint = Assert.IsAssignableFrom<DependencyObject>(header.InputHitTest(new Point(307, 24)));
        Assert.True(bar.IsAncestorOf(hint));
        Assert.False(WindowDrag.CanStart(header, hint));

        Pointer(bar, Mouse.MouseEnterEvent);
        Pointer(bar, Mouse.MouseLeaveEvent);
        Assert.True(bar.IsExpanded);
        Pointer(bar, Mouse.MouseEnterEvent);
        await Task.Delay(320);
        Assert.True(bar.IsExpanded);

        Pointer(bar, Mouse.MouseLeaveEvent);
        await Task.Delay(320);
        Assert.False(bar.IsExpanded);
        Assert.Null(bar.Clip);
        Pointer(bar, Mouse.MouseEnterEvent);
        header.Visibility = Visibility.Collapsed;
        Assert.False(bar.IsExpanded);
    });

    [Fact]
    public Task RoomDetailsGetRemainingSpaceAndResizingDoesNotMoveTheLastButton() => host.RunAsync(() =>
    {
        RoomDetails details = new();
        details.SetRoom(new Room(101, 7, "模拟主播", "周末音乐会", true, null) { Area = "音乐" });
        ShortcutBar bar = new();
        Border room = new() { Width = 180 };
        HeaderPanel header = new() { Children = { room, details, bar } };
        ToolbarItem[] order = ToolbarItem.Defaults("主播");
        bar.Configure(order, Screen.Chat, 400);
        Layout(header, 371);
        Assert.True(details.ActualWidth < 108);
        Assert.Equal(Visibility.Collapsed, details.Children[0].Visibility);
        Pointer(bar, Mouse.MouseEnterEvent);
        Assert.True(bar.IsExpanded);
        Layout(header, 612);
        Assert.False(bar.IsExpanded);
        Assert.True(details.ActualWidth >= 108);
        Assert.Equal(Visibility.Visible, details.Children[0].Visibility);
        Assert.Equal(bar.ActualWidth, bar.RestingWidth);
        Assert.Equal(612, bar.TranslatePoint(new Point(bar.ActualWidth, 0), header).X);
        room.Width = 120;
        Layout(header, 371);
        Assert.Equal(bar.ActualWidth, bar.RestingWidth);
        Assert.False(bar.IsExpanded);
        Assert.Equal(371, bar.TranslatePoint(new Point(bar.ActualWidth, 0), header).X);
    });

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    public Task IconsRemainInsideTheHeaderOnWholePixelsAtDifferentScales(double scale) => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        Border title = new() { Width = 137 };
        HeaderPanel header = new() { UseLayoutRounding = true, Children = { title, new RoomDetails(), bar } };
        ToolbarItem[] order = ToolbarItem.Defaults("主播").Select(item => item with
        {
            Visibility = ToolbarVisibility.Visible
        }).ToArray();
        // 离屏可视树没有 HWND，必须在按钮加入树后再向整棵树分发 DPI。
        bar.Configure(order, Screen.Chat, 240);
        VisualTreeHelper.SetRootDpi(header, new DpiScale(scale, scale));
        foreach (int window in new[] { 240, 279, 300, 335, 336, 360, 432, 532, 728 })
        {
            bar.Collapse();
            bar.Configure(order, Screen.Chat, window);
            Layout(header, window - 19);
            Assert.True(title.ActualWidth < header.ActualWidth - bar.RestingWidth);
            Pointer(bar, Mouse.MouseEnterEvent);
            header.UpdateLayout();
            var bounds = bar.Children.OfType<Button>().Where(button => button.Visibility == Visibility.Visible)
                .Select(button => button.TransformToAncestor(header).TransformBounds(new Rect(button.RenderSize)))
                .OrderBy(rect => rect.Left).ToArray();
            Assert.NotEmpty(bounds);
            Assert.True(bounds[0].Left >= -0.01);
            Assert.Equal(header.ActualWidth, bounds[^1].Right, 4);
            for (int i = 0; i < bounds.Length; i++)
            {
                double x = bounds[i].Left * scale;
                Assert.Equal(Math.Round(x), x, 4);
                if (i > 0)
                {
                    Assert.Equal(bounds[i - 1].Right, bounds[i].Left, 4);
                }
            }
        }
    });
}
