using Avalonia.Input;
using Avalonia.Media;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Services.Captions;
using DanmakuLite.ViewModels.Rankings;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class RoomToolTests(UiHost ui)
{
    [Fact]
    public Task StatisticsWrapBelowTabsAndScrollOneLineAtATime() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        using ThemeHost host = new(new Border(), 316, 378);
        Window owner = host.Window;
        DesktopActions desktop = new(owner, _ => { }, true);
        SpeechController speech = new(() => false, (_, _) => Task.CompletedTask, (_, _, _) => Task.CompletedTask);
        ChatPage page = new(owner, context, desktop, speech, () => { }, _ => { });
        try
        {
            owner.Content = page;
            MessageTimeline timeline = new();
            LiveEventKind[] statistics = Enum.GetValues<LiveEventKind>().Where(MessageTimeline.IsStatistic).ToArray();
            timeline.SetVisibleEvents(statistics);
            timeline.SeedStatistics(statistics.ToDictionary(kind => kind,
                kind => kind == LiveEventKind.Rank ? RankPages.LongName : "123,456"));
            page.Attach(SampleRoom.First, timeline);
            page.Status(true, true, "暂时无法连接到直播间");
            page.SetVisible(true);
            await Flush(owner);
            StatisticsStrip strip = Assert.Single(page.GetVisualDescendants().OfType<StatisticsStrip>());
            ScrollViewer scroll = Assert.Single(strip.GetVisualDescendants().OfType<ScrollViewer>());
            Assert.True(strip.IsEffectivelyVisible);
            Assert.True(page.Workspace.TabHost.Bounds.Bottom <= strip.Bounds.Top);
            Assert.Equal(54, scroll.MaxHeight);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            TextBlock rank = Assert.Single(scroll.GetVisualDescendants().OfType<TextBlock>(),
                label => label.Text?.Contains(RankPages.LongName, StringComparison.Ordinal) == true);
            Assert.Equal(TextWrapping.Wrap, rank.TextWrapping);
            Assert.Equal(TextTrimming.None, rank.TextTrimming);
            UiHost.Render(owner, "statistics");
            owner.MouseWheel(host.Hover(scroll), new Vector(0, -1));
            await Flush(owner);
            Assert.Equal(18, scroll.Offset.Y);
            owner.Height = 228;
            await Flush(owner);
            Assert.Equal(18, scroll.MaxHeight);
            page.Attach(SampleRoom.First + 1, new MessageTimeline());
            await Flush(owner);
            Assert.Equal(0, scroll.Offset.Y);
            Assert.False(strip.IsVisible);
        }
        finally
        {
            page.Close();
        }
    });

    [Fact]
    public Task GuardPagesLoadOnlyOnDemandAndKeepFullNames() => ui.RunAsync(async () =>
    {
        using ThemeHost host = new(new Border(), 340, 266);
        Window owner = host.Window;
        DesktopActions desktop = new(owner, _ => { }, true);
        RankPages source = new();
        RankListViewModel model = new(RoomRankKind.GuardWeekly);
        model.Attach(source, 1, 1);
        RankPane pane = new(model, desktop);
        owner.Content = pane;
        await Flush(owner);
        Assert.Empty(source.Calls);
        await model.SetVisibleAsync(true);
        await Flush(owner);
        Assert.Equal((RoomRankKind.GuardWeekly, 1), Assert.Single(source.Calls));
        ListBox entries = Assert.Single(pane.GetVisualDescendants().OfType<ListBox>());
        TextBlock first = Assert.Single(entries.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Text == RankPages.LongName);
        Assert.Equal(TextWrapping.Wrap, first.TextWrapping);
        Assert.Equal(TextTrimming.None, first.TextTrimming);
        Assert.Equal(20, entries.ItemCount);
        Assert.True(entries.GetRealizedContainers().Count() < 20);
        UiHost.Render(owner, "guards");
        double wide = first.Bounds.Height;
        owner.Width = 216;
        owner.Height = 312;
        await Flush(owner);
        Assert.True(first.Bounds.Height >= wide);
        Assert.Single(source.Calls);
        UiHost.Render(owner, "guards-narrow");
        ScrollViewer viewer = Assert.Single(entries.GetVisualDescendants().OfType<ScrollViewer>());
        viewer.ScrollToEnd();
        await Flush(owner);
        Assert.Equal(40, entries.ItemCount);
        Assert.Equal((RoomRankKind.GuardWeekly, 2), source.Calls[^1]);
        Assert.Equal(2, source.Calls.Count);
        SegmentPicker picker = Assert.Single(pane.GetVisualDescendants().OfType<SegmentPicker>());
        TaskCompletionSource loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        model.Changed += () =>
        {
            if (!model.IsLoading && model.Kind == RoomRankKind.GuardAccompany && model.Items is { Count: > 0 })
            {
                loaded.TrySetResult();
            }
        };
        Point at = host.Hover(picker[2]);
        owner.MouseDown(at, MouseButton.Left);
        owner.MouseUp(at, MouseButton.Left);
        await loaded.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Flush(owner);
        Assert.Equal((RoomRankKind.GuardAccompany, 1), source.Calls[^1]);
        Assert.Equal(2, picker.SelectedIndex);
        Assert.Contains(entries.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == "88 天");
        await model.SetVisibleAsync(false);
    });

    private static async Task Flush(Window owner)
    {
        owner.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        owner.UpdateLayout();
    }
}
