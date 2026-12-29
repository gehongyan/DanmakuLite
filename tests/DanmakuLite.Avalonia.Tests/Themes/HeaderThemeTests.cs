using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Rooms;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class HeaderThemeTests(UiHost ui)
{
    [Theory]
    [InlineData(336)]
    [InlineData(790)]
    public Task RepeatedContextMenuSwitchesKeepRightAlignedButtonsSeparate(int width) => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        ContextMenu? opened = null;
        using var subscription = MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu, _) => opened = menu);
        try
        {
            window.Show();
            await window.Ready;
            window.Width = width;
            window.Context.Settings.AnimationMode = AnimationMode.Always;
            window.Shell.ApplySettings();
            await Flush(window);
            ShortcutStrip strip = window.Shell.Header.Strip;
            for (int i = 0; i < 10; i++)
            {
                Button last = VisibleButtons(strip)[^1];
                Point point = Center(last, window);
                window.MouseMove(point);
                window.MouseDown(point, MouseButton.Right);
                window.MouseUp(point, MouseButton.Right);
                await Flush(window);
                ContextMenu menu = Assert.IsType<ContextMenu>(opened);
                Assert.True(menu.IsOpen);
                MenuItem switcher = Assert.Single(menu.Items.OfType<MenuItem>(),
                    item => item.Header is string label && label.StartsWith("切换到", StringComparison.Ordinal));
                var before = window.Context.Settings.CurrentPreset;
                switcher.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                menu.Close();
                opened = null;
                await Flush(window);
                Assert.NotEqual(before, window.Context.Settings.CurrentPreset);
                AssertAligned(strip);
            }
            UiHost.Render(window, $"header-switched-{width}");
        }
        finally
        {
            opened?.Close();
            window.Close();
        }
    });

    private static Button[] VisibleButtons(ShortcutStrip strip) => strip.Children.OfType<Button>()
        .Where(button => button.IsEffectivelyVisible)
        .OrderBy(button => button.Bounds.Left)
        .ToArray();

    private static void AssertAligned(ShortcutStrip strip)
    {
        Button[] visible = VisibleButtons(strip);
        Assert.True(visible.Length > 1);
        Assert.Equal(strip.Bounds.Width, strip.ExpandedWidth);
        Assert.Equal(strip.Bounds.Width, visible[^1].Bounds.Right);
        for (int index = 1; index < visible.Length; index++)
        {
            Assert.Equal(visible[index - 1].Bounds.Right, visible[index].Bounds.Left);
        }
    }

    [Fact]
    public Task SwitchingModesWithLiveCaptionsRepositionsShortcutsWithoutResizing() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Shell.Captions.Toggle();
            await Flush(window);
            ShortcutStrip strip = window.Shell.Header.Strip;
            for (int i = 0; i < 2; i++)
            {
                window.Shell.ChangeMode();
                await Flush(window);
                AssertAligned(strip);
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task GripCoversTheWholeCornerAndMiniModeResizesOnlyHorizontally() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Flush(window);
            var grip = window.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                .Single(path => path.Classes.Contains("resize"));
            Size size = window.Bounds.Size;
            Point target = new(size.Width - 11, size.Height - 11);
            Assert.Equal(WindowEdge.SouthEast, WindowGrip.Edge(target, size));
            Assert.Null(WindowGrip.Edge(target, size, horizontalOnly: true));
            Assert.Equal(WindowEdge.East, WindowGrip.Edge(new Point(size.Width - 3, 1), size, true));
            Assert.Null(WindowGrip.Edge(new Point(size.Width - 17, size.Height - 17), size));
            Assert.Equal(1, Motion.GetScale(grip));
            window.MouseMove(target);
            Assert.Equal(1.1, Motion.GetScale(grip));
            Assert.Equal(Palette.Current.AccentLine.Color, ColorOf(grip.Stroke));
            UiHost.Render(window, "grip-hover");
            window.MouseMove(new Point(40, 40));
            Assert.Equal(1, Motion.GetScale(grip));
            Assert.Equal(Palette.Current.Handle.Color, ColorOf(grip.Stroke));
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ChangingMonitorScaleKeepsTheTrailingButtonFixedDuringExpansion() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Context.Settings.AnimationMode = AnimationMode.Off;
            window.Shell.ApplySettings();
            window.Width = 336;
            window.Height = 420;
            ShortcutStrip strip = window.Shell.Header.Strip;
            await Flush(window);
            StatisticsStrip stats = Assert.Single(window.GetVisualDescendants().OfType<StatisticsStrip>());
            stats.Update(window.Shell.Timeline.Feed);
            foreach (double scale in new[] { 1.25, 1.5, 2, 1 })
            {
                window.MouseMove(new Point(5, 100));
                strip.Collapse();
                window.SetRenderScaling(scale);
                await Flush(window);
                Assert.False(strip.Expanded);
                Button last = strip.Children.OfType<Button>().Last(item => item.IsVisible);
                Point before = Center(last, window);
                window.MouseMove(before);
                await Flush(window);
                Assert.True(strip.Expanded);
                Assert.Equal(before, Center(last, window));
                Assert.True(before.X + last.Bounds.Width / 2 <= window.Bounds.Width);
                UiHost.Render(window, $"header-scale-{scale * 100:0}");
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task NarrowStripExpandsToTheLeftAndLeavesAvatarInteractiveAtRest() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Context.Settings.AnimationMode = AnimationMode.Off;
            window.Shell.ApplySettings();
            window.Width = 336;
            await Flush(window);
            WindowHeader header = window.Shell.Header;
            ShortcutStrip strip = header.Strip;
            Assert.Equal(55, header.Bounds.Height);
            Assert.False(strip.Expanded);
            Assert.True(strip.RestingWidth < strip.ExpandedWidth);
            var buttons = strip.Children.OfType<Button>().Where(item => item.IsVisible).ToArray();
            Button right = buttons.Last();
            Assert.Equal("隐藏到托盘", ToolTip.GetTip(right));
            Assert.Equal(28, right.Bounds.Width);
            Point before = Center(right, window);
            Button avatar = header.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Classes.Contains("portrait"));
            Point at = Center(avatar, window);
            window.MouseMove(at);
            Assert.True(avatar.IsPointerOver);
            Assert.Equal(Palette.Current.Mint.Color, ColorOf(avatar.BorderBrush));
            window.MouseDown(at, MouseButton.Left);
            Assert.Equal(0.8, Part<Border>(avatar, "Body").Opacity);
            window.MouseUp(at, MouseButton.Left);
            Assert.False(strip.Expanded);
            UiHost.Render(window, "header-avatar");
            window.MouseMove(before);
            await Flush(window);
            Assert.True(strip.Expanded);
            Assert.Equal(before, Center(right, window));
            Assert.True(strip.Children.OfType<Button>().Count(item => item.IsVisible) > buttons.Length);
            Assert.Contains(header.GetVisualDescendants(), element => element.OpacityMask is LinearGradientBrush);
            Assert.Equal(Colors.Transparent, ColorOf(strip.Background));
            UiHost.Render(window, "header-expanded");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            await Flush(window);
            Assert.False(strip.Expanded);
            Assert.DoesNotContain(header.GetVisualDescendants(), element => element.OpacityMask != null);
            Assert.Equal(Screen.Chat, window.Shell.Page);
            Button room = header.GetVisualDescendants().OfType<Button>()
                .Single(button => ToolTip.GetTip(button) is string tip
                    && tip.EndsWith("切换直播间", StringComparison.Ordinal));
            Point roomAt = Center(room, window);
            window.MouseMove(roomAt);
            window.MouseDown(roomAt, MouseButton.Left);
            window.MouseUp(roomAt, MouseButton.Left);
            Assert.Equal(Screen.Rooms, window.Shell.Page);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task LongRoomNamesWrapWithoutEllipsisAndLeaveAShortcutTarget() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Width = 256;
            await Flush(window);
            string name = "一个测试窄窗口里所有汉字和数字都能完整显示的超长名字12345";
            window.Shell.Header.SetRoom(window.Shell.Session!.Room with { Name = name });
            await Flush(window);
            WindowHeader header = window.Shell.Header;
            TextBlock label = header.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text == name);
            Assert.Equal(TextWrapping.Wrap, label.TextWrapping);
            Assert.Equal(TextTrimming.None, label.TextTrimming);
            Assert.True(label.TextLayout.TextLines.Count > 1);
            Assert.True(label.Bounds.Height <= header.Bounds.Height);
            Assert.True(header.Strip.RestingWidth >= 16);
            Assert.False(header.Strip.Expanded);
            UiHost.Render(window, "header-long-name");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task LoginUsesWhiteQrSurfaceWithoutStartingAnAccountRequest() => ui.Run(() =>
    {
        LoginPage login = new();
        using ThemeHost host = new(login, 346, 359);
        Border qr = Assert.Single(login.GetVisualDescendants().OfType<Border>(), b => b.Width == 178);
        Assert.Equal(Colors.White, ColorOf(qr.Background));
        Assert.Equal(178, qr.Bounds.Height);
        Assert.Equal(new CornerRadius(12), qr.CornerRadius);
        Assert.Equal(new Thickness(7), qr.Padding);
        UiHost.Render(host.Window, "login");
    });

    private static Point Center(Control element, Window root) =>
        element.TranslatePoint(new Point(element.Bounds.Width / 2, element.Bounds.Height / 2), root)!.Value;

    private static async Task Flush(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }
}
