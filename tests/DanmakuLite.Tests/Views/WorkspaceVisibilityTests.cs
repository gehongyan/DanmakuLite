using DanmakuLite.Models.Layout;
using DanmakuLite.Views.Messages;
using DanmakuLite.Views.Workspace;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Models;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class WorkspaceVisibilityTests(WpfTestHost host)
{
    private const FeedGroup Support = FeedGroup.Gift | FeedGroup.SuperChat | FeedGroup.Guard;
    private const FeedGroup Activity = FeedGroup.Entrance | FeedGroup.Interaction | FeedGroup.Activity | FeedGroup.Room;

    private static MessageWorkspace Create(Grid grid) =>
        new(grid, new ChatViewModel(), new ChatTemplateSelector(new ChatView().Resources), () => { });

    private static void Arrange(Grid grid, int width = 920)
    {
        grid.Measure(new Size(width, 460));
        grid.Arrange(new Rect(0, 0, width, 460));
        grid.UpdateLayout();
    }

    [Fact]
    public Task HiddenBranchDoesNotConsumeWidthAndResizingUpdatesTheOriginalBranch() => host.RunAsync(() =>
    {
        var grid = new Grid();
        var workspace = Create(grid);
        var layout = WorkspaceLayout.Create(new(), 3);
        var settings = new ChatLayout { Workspace = layout };
        workspace.LayoutEdited += next => settings = next;
        workspace.Configure(settings, false, false, FeedGroup.Gift | FeedGroup.Interaction);
        Arrange(grid, 620);
        Assert.Same(layout, settings.Workspace);
        Assert.Equal([FeedGroup.Gift, FeedGroup.Interaction], workspace.Panes.Select(p => p.Groups));
        var split = Assert.IsType<PaneSplit>(grid.Children[0]);
        var splitter = Assert.IsType<GridSplitter>(split.Children[2]);
        foreach (double ratio in new[] { .55, .45 })
        {
            split.ColumnDefinitions[0].Width = new GridLength(ratio, GridUnitType.Star);
            split.ColumnDefinitions[2].Width = new GridLength(1 - ratio, GridUnitType.Star);
            split.UpdateLayout();
            splitter.RaiseEvent(new DragCompletedEventArgs(20, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });
            Assert.Equal(ratio, settings.Workspace!.Root.Second!.Ratio, 2);
            Assert.Equal(layout.Root.Ratio, settings.Workspace.Root.Ratio);
            Assert.True(settings.Workspace.IsValid());
        }
        Arrange(grid);
        workspace.Configure(settings, false, false);
        Assert.Equal([FeedGroup.Chat, Support, Activity], workspace.Panes.Select(p => p.Groups));
    });

    [Fact]
    public Task RemainingMixedPaneCanBeSplitWithoutMovingDisabledGroups() => host.RunAsync(() =>
    {
        var grid = new Grid();
        var workspace = Create(grid);
        var layout = WorkspaceLayout.Create(new(), 2);
        var settings = new ChatLayout { Workspace = layout };
        workspace.LayoutEdited += next => settings = next;
        const FeedGroup available = FeedGroup.Gift | FeedGroup.SuperChat;
        workspace.Configure(settings, false, false, available);
        Arrange(grid);
        Assert.True(workspace.IsSplit);
        var surface = Assert.IsType<PaneSurface>(grid.Children[0]);
        Assert.Equal(available, surface.Groups);
        Assert.Equal("礼物 · SC", surface.Title);
        Assert.Equal(["⠿", "礼物", "SC"], surface.Handles.Children.OfType<Thumb>().Select(t => (string)t.DataContext));
        workspace.Edit(layout.Dock(FeedGroup.Gift, surface.Groups, DockPosition.Top));
        Assert.Equal([FeedGroup.Gift, FeedGroup.SuperChat], workspace.Panes.Select(p => p.Groups));
        Assert.True(settings.Workspace!.IsValid());
        workspace.Configure(settings, false, false);
        Assert.Equal([FeedGroup.Chat, FeedGroup.Gift, FeedGroup.SuperChat | FeedGroup.Guard | Activity],
            workspace.Panes.Select(p => p.Groups));
    });

    [Fact]
    public Task TurningOffEntireWindowsOrAllEventsRestoresTheSavedLayoutWhenReenabled() => host.RunAsync(() =>
    {
        var grid = new Grid();
        var workspace = Create(grid);
        var owner = new Window { ShowInTaskbar = false, ShowActivated = false, Content = grid };
        try
        {
            var layout = WorkspaceLayout.Create(new(), 3).Float(Support, 20, 20).Float(Activity, 40, 40);
            var settings = new ChatLayout { Workspace = layout };
            workspace.LayoutEdited += next => settings = next;
            workspace.Configure(settings, false, false);
            Arrange(grid);
            Assert.Equal(2, owner.OwnedWindows.Count);
            workspace.Configure(settings, false, false, FeedGroup.Chat | FeedGroup.SuperChat);
            Assert.Equal("SC", Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>()).Title);
            Assert.Equal([FeedGroup.Chat, FeedGroup.SuperChat], workspace.Panes.Select(p => p.Groups));
            workspace.Configure(settings, false, false, FeedGroup.Gift | FeedGroup.Interaction);
            Assert.Equal("互动", Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>()).Title);
            Assert.Equal([FeedGroup.Gift, FeedGroup.Interaction], workspace.Panes.Select(p => p.Groups));
            foreach (var available in new[] { FeedGroup.Gift, FeedGroup.None })
            {
                workspace.Configure(settings, false, false, available);
                Assert.Empty(owner.OwnedWindows);
                Assert.False(workspace.IsSplit);
                Assert.Equal(available, Assert.Single(workspace.Panes).Groups);
                Assert.IsType<DockPanel>(grid.Children[0]);
            }
            workspace.Configure(settings, false, false);
            Assert.Equal(2, owner.OwnedWindows.Count);
            Assert.Equal([FeedGroup.Chat, Support, Activity], workspace.Panes.Select(p => p.Groups));
            Assert.Same(layout, settings.Workspace);
        }
        finally
        {
            workspace.CloseWindows();
            owner.Close();
        }
    });
}
