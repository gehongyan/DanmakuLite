using Avalonia.Input;
using Avalonia.Media;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Models.Layout;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class WorkspaceThemeTests(UiHost ui)
{
    [Fact]
    public Task ATooltipConstrainedToTheTabDoesNotInterceptThePointer() => ui.Run(() =>
    {
        bool clicked = false;
        GroupTab tab = new(FeedGroup.SuperChat, "SC", true, _ => clicked = true);
        tab.Update(false, 0);
        ToolTip.SetPlacement(tab, PlacementMode.Center);
        ToolTip.SetShowDelay(tab, 0);
        using ThemeHost host = new(tab, 120, 35);
        Point center = new(60, 17);
        host.Window.MouseMove(center);
        host.Window.UpdateLayout();
        Assert.True(ToolTip.GetIsOpen(tab));
        var hit = host.Window.InputHitTest(center);
        Assert.True(tab.IsPointerOver, $"悬停命中 {hit?.GetType().Name}");
        host.Window.MouseDown(center, MouseButton.Left);
        host.Window.MouseUp(center, MouseButton.Left);
        Assert.True(clicked);
    });

    [Fact]
    public Task TabsUseSeparateBadgeSpaceAndKeepTheUnderlineUnderOnlyTheSelectedLabel() => ui.Run(() =>
    {
        FeedGroup clicked = FeedGroup.None;
        const FeedGroup groups = FeedGroup.Chat | FeedGroup.Gift | FeedGroup.SuperChat | FeedGroup.Guard
            | FeedGroup.Activity | FeedGroup.Room;
        GroupStrip strip = new(new ChatLayout(), groups, true, group => clicked = group, _ => [], null)
        {
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top
        };
        using ThemeHost host = new(strip, 380, 35);
        var tabs = strip.GetVisualDescendants().OfType<GroupTab>().ToArray();
        Assert.Equal(7, tabs.Length);
        foreach (GroupTab tab in tabs)
        {
            tab.Update(tab.Group == FeedGroup.None, 0);
        }
        host.Window.UpdateLayout();
        Assert.Equal(35, strip.Bounds.Height);
        Assert.Equal(34, tabs[0].Bounds.Height);
        Assert.Equal(Palette.Current.Mint.Color, ColorOf(tabs[0].Foreground));
        UiHost.Render(host.Window, "tabs");
        GroupTab sc = tabs.Single(tab => tab.Group == FeedGroup.SuperChat);
        double before = sc.Bounds.Width;
        Point point = host.Hover(sc);
        Assert.Equal(Palette.Current.Input.Color, ColorOf(sc.Background));
        UiHost.Render(host.Window, "tabs-hover");
        host.Window.MouseDown(point, MouseButton.Left);
        Assert.Equal(Palette.Current.PressedPanel.Color, ColorOf(sc.Background));
        Assert.Equal(Palette.Current.Mint.Color, ColorOf(sc.Foreground));
        Assert.Equal(1, Part<Border>(sc, "Body").Opacity);
        UiHost.Render(host.Window, "tabs-pressed");
        host.Window.MouseUp(point, MouseButton.Left);
        Assert.Equal(FeedGroup.SuperChat, clicked);
        tabs[0].Update(false, 0);
        sc.Update(true, 125);
        host.Window.MouseMove(new Point(365, 20));
        host.Window.UpdateLayout();
        TextBlock count = Assert.Single(sc.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "125");
        Border badge = Assert.IsType<Border>(count.Parent);
        Assert.Equal(Color.Parse("#C82B50"), ColorOf(badge.Background));
        Assert.Equal(14, badge.Bounds.Height);
        Assert.Equal(1, badge.TranslatePoint(default, sc)!.Value.Y);
        Assert.True(sc.Bounds.Width > before);
        Border underline = Assert.Single(sc.GetVisualDescendants().OfType<Border>(), b => b.Height == 2);
        Assert.True(underline.IsVisible);
        Assert.Equal(32, underline.TranslatePoint(default, sc)!.Value.Y);
        Assert.True(underline.Bounds.Width < sc.Bounds.Width);
        UiHost.Render(host.Window, "tabs-count");
    });

    [Fact]
    public Task SplitHeadersWrapTheActionsTogetherAndPreserveTheReadMode() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Flush(window);
            var panes = window.GetVisualDescendants().OfType<MessagePane>().ToArray();
            MessagePane chat = panes.Single(p => p.Groups == FeedGroup.Chat);
            MessagePane others = panes.Single(p => p.Groups.HasFlag(FeedGroup.SuperChat));
            Assert.False(ActionIn(chat).IsVisible);
            Button grip = GroupGrip(others);
            Assert.True(GroupGrip(chat).IsEffectivelyVisible);
            Assert.Single(chat.GetVisualDescendants().OfType<GroupTab>());
            Button read = ActionIn(others);
            Assert.True(read.IsEffectivelyEnabled);
            TextBlock count = Assert.Single(others.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Text?.StartsWith("待处理 ", StringComparison.Ordinal) == true);
            Border badge = Assert.IsType<Border>(count.Parent);
            Assert.Equal(Palette.Current.Gold.Color, ColorOf(badge.Background));
            Assert.Same(badge.Parent, read.Parent);
            Assert.True(read.TranslatePoint(default, others)!.Value.Y >
                grip.TranslatePoint(default, others)!.Value.Y);
            UiHost.Render(window, "workspace-wrap");
            Point point = Center(read, window);
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            await Flush(window);
            Assert.False(badge.IsVisible);
            Assert.True(read.IsVisible);
            Assert.False(read.IsEnabled);
            Assert.Equal(Palette.Current.InactiveRead.Color, ColorOf(read.Foreground));

            static Button ActionIn(Control parent) => Assert.Single(parent.GetVisualDescendants().OfType<Button>(),
                button => button.Content as string == "一键已读");
        }
        finally
        {
            window.Close();
        }
    });

    private static Button GroupGrip(Control pane) => Assert.Single(pane.GetVisualDescendants().OfType<Button>(),
        button => button.Content as string == "⠿");

    [Fact]
    public Task FallbackShowsTheGripAndExplainsWhyDraggingIsUnavailable() => ui.Run(() =>
    {
        Panel root = new();
        using ThemeHost host = new(root, 340, 150);
        bool committed = false;
        DockGesture gesture = new(host.Window, () => false, (_, _, _) => null, (_, _, _, _) => committed = true);
        GroupStrip strip = new(new ChatLayout(), FeedGroup.Captions, false, _ => { }, _ => [], gesture);
        root.Children.Add(gesture.Surface(FeedGroup.Captions, strip, false));
        host.Window.UpdateLayout();
        Button grip = GroupGrip(root);
        Assert.DoesNotContain("点击", Assert.IsType<string>(ToolTip.GetTip(grip)));
        Assert.Null(grip.ContextMenu);
        Point start = host.Hover(grip);
        Point outside = new(380, 170);
        host.Window.MouseDown(start, MouseButton.Left);
        host.Window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
        host.Window.UpdateLayout();
        DropHint hint = Assert.Single(root.GetVisualDescendants().OfType<DropHint>());
        Assert.True(hint.IsVisible);
        Assert.Contains(hint.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "拉大窗口恢复原布局后可拖放");
        host.Window.MouseUp(outside, MouseButton.Left);
        Assert.False(hint.IsVisible);
        Assert.False(committed);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task HandleDragPreviewsDockingAndEscapeCancelsTheGesture(bool wholePane) => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Flush(window);
            ChatWorkspace workspace = window.Shell.Timeline.Workspace;
            WorkspaceLayout? saved = workspace.Current;
            MessagePane chat = workspace.GetVisualDescendants().OfType<MessagePane>()
                .Single(item => item.Groups == FeedGroup.Chat);
            Button handle = wholePane ? GroupGrip(chat) : workspace.GetVisualDescendants().OfType<GroupTab>()
                .Single(item => item.Group == FeedGroup.SuperChat);
            Point source = Center(handle, window);
            MessagePane other = workspace.GetVisualDescendants().OfType<MessagePane>()
                .Single(item => item != chat);
            Point target = Center(wholePane ? other : chat, window);
            FeedGroup merged = FeedGroup.Chat | (wholePane ? other.Groups : FeedGroup.SuperChat);
            Assert.Equal(Palette.Current.Input.Color, ColorOf(handle.Background));
            window.MouseMove(source);
            Assert.Equal(Palette.Current.AccentPanel.Color, ColorOf(handle.Background));
            window.MouseDown(source, MouseButton.Left);
            Assert.Equal(Palette.Current.PressedPanel.Color, ColorOf(handle.Background));
            window.MouseMove(target, RawInputModifiers.LeftMouseButton);
            await Flush(window);
            Assert.Contains("dragging", handle.Classes);
            DropHint hint = Assert.Single(workspace.GetVisualDescendants().OfType<DropHint>(), h => h.IsVisible);
            Assert.Contains(hint.GetVisualDescendants().OfType<TextBlock>(), item => item.Text == "合并到此处");
            UiHost.Render(window, wholePane ? "workspace-drop-grip" : "workspace-drop");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.MouseUp(target, MouseButton.Left);
            await Flush(window);
            Assert.False(hint.IsVisible);
            Assert.DoesNotContain("dragging", handle.Classes);
            Assert.Equal(saved, workspace.Current);
            Assert.Equal(Screen.Chat, window.Shell.Page);

            window.MouseMove(source);
            window.MouseDown(source, MouseButton.Left);
            window.MouseMove(target, RawInputModifiers.LeftMouseButton);
            window.MouseUp(target, MouseButton.Left);
            await Flush(window);
            Assert.NotEqual(saved, workspace.Current);
            Assert.Contains(workspace.GetVisualDescendants().OfType<MessagePane>(),
                pane => pane.Groups == merged);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task DraggingOutsideTheWindowAndDockingThroughTheHeaderKeepsLiveItems() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Flush(window);
            ChatWorkspace workspace = window.Shell.Timeline.Workspace;
            int pending = window.Shell.Timeline.Feed.TotalUnread;
            GroupTab handle = workspace.GetVisualDescendants().OfType<GroupTab>()
                .Single(item => item.Group == FeedGroup.SuperChat);
            Point start = Center(handle, window);
            Point outside = new(window.Width + 24, 110);
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            await Flush(window);
            DropHint hint = Assert.Single(workspace.GetVisualDescendants().OfType<DropHint>(), h => h.IsVisible);
            Assert.Contains(hint.GetVisualDescendants().OfType<TextBlock>(), item => item.Text == "松开以浮动");
            window.MouseUp(outside, MouseButton.Left);
            await Flush(window);
            PanelWindow floating = Assert.Single(workspace.Windows);
            await Flush(floating);
            Assert.Equal(WindowDecorations.None, floating.WindowDecorations);
            Assert.True(workspace.Floating(FeedGroup.SuperChat));
            Button dock = Assert.Single(floating.GetVisualDescendants().OfType<Button>(),
                item => item.Content as string == "收回");
            Point point = Center(dock, floating);
            floating.MouseMove(point);
            Assert.Equal(Palette.Current.AccentPanel.Color, ColorOf(dock.Background));
            UiHost.Render(floating, "workspace-dock");
            floating.MouseDown(point, MouseButton.Left);
            floating.MouseUp(point, MouseButton.Left);
            await Flush(window);
            Assert.Empty(workspace.Windows);
            Assert.False(workspace.Floating(FeedGroup.SuperChat));
            Assert.Equal(pending, window.Shell.Timeline.Feed.TotalUnread);
        }
        finally
        {
            window.Close();
        }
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
