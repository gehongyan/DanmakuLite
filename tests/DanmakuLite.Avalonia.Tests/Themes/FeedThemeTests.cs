using Avalonia.Automation;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class FeedThemeTests(UiHost ui)
{
    [Theory]
    [InlineData(390)]
    [InlineData(790)]
    public Task SampleTimelineRendersBothLayouts(int width) => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        using ThemeHost host = new(new Border(), width, 748);
        Window owner = host.Window;
        DesktopActions desktop = new(owner, _ => { }, true);
        SpeechController speech = new(() => false, (_, _) => Task.CompletedTask, (_, _, _) => Task.CompletedTask);
        ChatPage page = new(owner, context, desktop, speech, () => { }, _ => { });
        try
        {
            owner.Content = page;
            MessageTimeline timeline = new();
            for (int i = 0; i < 12; i++)
            {
                timeline.Accept(SampleMessages.At(i));
            }
            page.Attach(SampleRoom.First, timeline, SampleRoom.First);
            page.Status(true, true);
            page.SetVisible(true);
            await Flush(owner);
            page.Feed.Tick();
            await Flush(owner);
            Assert.Equal(width > 500, page.Workspace.Split);
            UiHost.Render(owner, $"feed-{width}");
        }
        finally
        {
            page.Close();
        }
    });

    [Fact]
    public Task PinnedRowsKeepFullNamesAndShareReadStateWithTheOriginal() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        using ThemeHost host = new(new Border(), 390, 700);
        Window owner = host.Window;
        DesktopActions desktop = new(owner, _ => { }, true);
        SpeechController speech = new(() => false, (_, _) => Task.CompletedTask, (_, _, _) => Task.CompletedTask);
        ChatPage page = new(owner, context, desktop, speech, () => { }, _ => { });
        try
        {
            const string fullName = "两行以上的昵称应该显示完整_ABCDEFGHIJKLMN_还有这些文字";
            owner.Content = page;
            MessageTimeline timeline = new();
            timeline.Accept(SampleMessages.At(3) with { Nickname = fullName });
            timeline.Accept(SampleMessages.At(7));
            page.Attach(SampleRoom.First, timeline);
            page.Status(true, true);
            page.SetVisible(true);
            await Flush(owner);
            FeedController feed = page.Feed;
            MessagePane pane = Assert.Single(feed.Panes);
            ChatLine sc = Assert.Single(pane.Feed.Items, x => x.Kind == MessageKind.SuperChat);
            ChatLine gift = Assert.Single(pane.Feed.Items, x => x.Kind == MessageKind.Gift);
            feed.Rows.Pin(gift);
            feed.Rows.Pin(sc);
            await Flush(owner);
            PinnedStrip strip = Assert.Single(pane.GetVisualDescendants().OfType<PinnedStrip>());
            Assert.True(strip.IsVisible);
            PinnedItem preview = Assert.Single(strip.GetVisualDescendants().OfType<PinnedItem>());
            Assert.Same(sc, preview.DataContext);
            TextBlock heading = Assert.Single(preview.GetVisualDescendants().OfType<TextBlock>(),
                label => label.Text?.Contains(fullName, StringComparison.Ordinal) == true);
            Assert.Equal(TextWrapping.Wrap, heading.TextWrapping);
            Assert.Equal(TextTrimming.None, heading.TextTrimming);
            Assert.True(heading.Bounds.Height > 20);
            UiHost.Render(owner, "pins-collapsed");

            Button header = Assert.Single(strip.GetVisualDescendants().OfType<Button>(), button =>
                button.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == "展开"));
            await Click(header);
            Assert.Equal(2, strip.GetVisualDescendants().OfType<PinnedItem>().Count());
            PinnedItem row = Assert.Single(strip.GetVisualDescendants().OfType<PinnedItem>(),
                item => item.DataContext == sc);
            Button read = Find(row, "标为已读");
            UiHost.Render(owner, "pins-expanded");
            await Click(read);
            Assert.True(sc.IsMarkedRead);
            Assert.Contains(sc, pane.Feed.Items);
            owner.MouseMove(new Point(1, 1));
            await Flush(owner);
            RowActions actions = Assert.Single(row.GetVisualDescendants().OfType<RowActions>());
            Assert.Equal(0, actions.Opacity);
            Assert.False(actions.IsHitTestVisible);
            host.Hover(row);
            Assert.Equal(1, actions.Opacity);
            Assert.True(actions.IsHitTestVisible);
            await Click(Find(row, "撤销已读"));
            Assert.False(sc.IsMarkedRead);
            await Click(Find(row, "取消置顶"));
            Assert.False(sc.IsPinned);
            Assert.True(gift.IsPinned);
            Assert.Same(gift, Assert.Single(strip.GetVisualDescendants().OfType<PinnedItem>()).DataContext);
            Assert.False(header.IsHitTestVisible);
            Assert.Contains(sc, pane.Feed.Items);
        }
        finally
        {
            page.Close();
        }

        static Button Find(Control row, string name) =>
            Assert.Single(row.GetVisualDescendants().OfType<Button>(), b => AutomationProperties.GetName(b) == name);

        async Task Click(Button button)
        {
            Point at = host.Hover(button);
            owner.MouseDown(at, MouseButton.Left);
            owner.MouseUp(at, MouseButton.Left);
            await Flush(owner);
        }
    });

    [Fact]
    public Task EntryKeepsNameAndBadgeButLeavesSpaceForTheFeed() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        using ThemeHost host = new(new Border(), 260, 100);
        DesktopActions desktop = new(host.Window, _ => { }, true);
        FeedController feed = new(context, desktop, _ => { });
        try
        {
            feed.Configure(false);
            feed.Attach(new MessageTimeline(), SampleRoom.First);
            ArrivalStrip strip = new(desktop, feed.Model);
            string name = new('长', 140);
            LiveMessage entry = SampleMessages.At(10) with
            {
                Nickname = name,
                UserId = SampleRoom.First,
                WealthLevel = 12
            };
            feed.Model.ShowWealthLevel = true;
            strip.Show(entry, feed, compact: false, strip: false);
            DockPanel.SetDock(strip, Dock.Bottom);
            host.Window.Content = new DockPanel { Children = { strip, new Border() } };
            await Flush(host.Window);
            Assert.InRange(strip.Bounds.Height, 1, 64);
            Assert.True(strip.Extent.Height > strip.Viewport.Height);
            Assert.Contains(strip.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Inlines?.OfType<Run>().Any(r => r.Text == name) == true);
            Assert.Contains(strip.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Text == "主播" && t.IsEffectivelyVisible);
            WealthIcon icon = Assert.Single(strip.GetVisualDescendants().OfType<WealthIcon>());
            Assert.True(icon.IsEffectivelyVisible);
            Assert.Equal("消费等级 12 级", ToolTip.GetTip(icon));
            strip.Show(entry with { IsAnonymous = true }, feed, compact: true, strip: false);
            await Flush(host.Window);
            Assert.DoesNotContain(strip.GetVisualDescendants().OfType<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == "主播");
            Assert.False(icon.IsEffectivelyVisible);
            Assert.Null(ToolTip.GetTip(icon));
            strip.Show(null, feed, compact: true, strip: false);
            Assert.False(strip.IsVisible);
        }
        finally
        {
            feed.Close();
        }
    });

    private static async Task Flush(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }
}
