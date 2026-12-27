using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views.Workspace;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MessageWorkspaceTests(WpfTestHost host)
{
    private static void Arrange(ChatView view, int width, int height = 504)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
    }

    private static IEnumerable<T> Children<T>(DependencyObject parent) where T : FrameworkElement
    {
        if (parent is T element) yield return element;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var item in Children<T>(VisualTreeHelper.GetChild(parent, i))) yield return item;
    }

    private static ChatView Create(AppSettings settings, MessageTimeline timeline)
    {
        settings.SetEventVisible(LiveEventKind.Enter, true);
        var view = new ChatView();
        view.LayoutEdited += layout => settings.ChatLayout = layout;
        view.Configure(settings, false);
        view.Attach(123, timeline);
        view.Status(true, true);
        timeline.Accept(new LiveMessage(MessageKind.Chat, "春", "你好", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.Gift, "夏", "花束", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "秋", "进入了直播间", DateTimeOffset.UnixEpoch)
            { Event = LiveEventKind.Enter });
        timeline.Accept(new LiveMessage(MessageKind.SuperChat, "冬", "晚上好", DateTimeOffset.UnixEpoch, "sc"));
        view.Refresh();
        return view;
    }

    [Fact]
    public Task ResizingAndFocusingTabsKeepsEachEventOnceAndPreservesReadMarks() => host.RunAsync(() =>
    {
        var settings = new AppSettings();
        settings.SwitchPreset("主播");
        settings.SetReadMode(LiveEventKind.Enter, ReadMode.Manual);
        settings.ChatLayout = new() { Columns = 3 };
        var view = Create(settings, new MessageTimeline());
        var workspace = view.Workspace;
        foreach (var (width, expected) in new[] { (336, 1), (640, 2), (920, 3) })
        {
            Arrange(view, width);
            Assert.Equal(expected, workspace.Panes.Count);
            Assert.Equal(4, workspace.Panes.Sum(p => p.Feed.Items.Count));
            Assert.Equal(3, view.Tabs.All.Unread);
            Assert.Equal(1, view.Tabs[FeedGroup.Entrance].Unread);
            Assert.Equal(0, view.Tabs[FeedGroup.Interaction].Unread);
            Assert.All(workspace.Panes, pane => Assert.True(VirtualizingPanel.GetIsVirtualizing(pane.Feed)));
        }
        Assert.Equal([1, 2, 1], workspace.Panes.Select(p => p.Feed.Items.Count));
        var line = Assert.IsType<ChatLine>(workspace.For(FeedGroup.Gift).Feed.Items[0]);
        var markRead = Children<Button>(workspace.For(FeedGroup.Gift).Feed)
            .Single(b => b.Name == "MarkRead" && b.DataContext == line);
        markRead.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(2, view.Tabs.All.Unread);
        Arrange(view, 334);
        Assert.Equal(Visibility.Visible, view.Tabs.Visibility);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Assert.Same(line, Assert.Single(view.Feed.Items.Cast<ChatLine>()));
        Assert.True(line.IsMarkedRead);
        view.Tabs.All.IsChecked = true;
        for (int i = 0; i < 5; i++)
        {
            Arrange(view, 334);
            Assert.Same(line, view.Feed.Items[1]);
            Arrange(view, 900);
            Assert.Same(line, workspace.For(FeedGroup.Gift).Feed.Items[0]);
            Assert.Equal(0, view.Tabs[FeedGroup.Gift].Unread);
        }
    });

    [Fact]
    public Task OnePaneCanPauseWhileTheOtherStillReceivesMessages() => host.RunAsync(() =>
    {
        var timeline = new MessageTimeline();
        var settings = new AppSettings { ChatLayout = new() };
        settings.SetEventVisible(LiveEventKind.SuperChatRecall, false);
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.OnDisplay);
        var view = Create(settings, timeline);
        Arrange(view, 650);
        var right = view.Workspace.For(FeedGroup.Gift);
        right.Paused = true;
        timeline.Accept(new LiveMessage(MessageKind.Chat, "春", "弹幕", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.Gift, "夏", "花束", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.SuperChatDelete, "", "", DateTimeOffset.UnixEpoch, "sc"));
        view.Refresh();
        Assert.Equal(2, view.Feed.Items.Count);
        Assert.Equal(3, right.Feed.Items.Count);
        Assert.Contains(right.Feed.Items.Cast<ChatLine>(), line => line.Id == "sc");
        Assert.Equal(1, view.Tabs.All.Unread);
        Assert.Equal(1, view.Tabs[FeedGroup.Gift].Unread);
        Assert.Contains("1 条新消息", (string)view.Jump.Content);
        view.Jump.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(4, right.Feed.Items.Count);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
    });

    [Fact]
    public Task AddingAPanelUsesTheRightEdgeThenFallsBackBelowAndNeverDuplicatesMessages() => host.RunAsync(() =>
    {
        var settings = new AppSettings { ChatLayout = new() };
        var view = Create(settings, new());
        var workspace = view.Workspace;
        Arrange(view, 336);
        Assert.False(workspace.AddPanel(FeedGroup.SuperChat));
        Arrange(view, 920);
        Assert.True(workspace.IsSeparatePanel(FeedGroup.Chat));
        Assert.False(workspace.CanAddPanel(FeedGroup.Chat));
        Assert.False(workspace.AddPanel(FeedGroup.Gift | FeedGroup.SuperChat));
        Assert.True(workspace.CanAddPanel(FeedGroup.SuperChat));
        Assert.Null(settings.ChatLayout.Workspace);
        Assert.True(workspace.AddPanel(FeedGroup.SuperChat));
        var saved = settings.ChatLayout.Workspace!;
        Assert.False(saved.Root.Second!.Vertical);
        Assert.Equal(FeedGroup.SuperChat, saved.Root.Second.Second!.Groups);
        Assert.True(workspace.IsSeparatePanel(FeedGroup.SuperChat));
        Assert.False(workspace.AddPanel(FeedGroup.SuperChat));
        Assert.True(workspace.AddPanel(FeedGroup.Gift));
        Assert.True(settings.ChatLayout.Workspace!.Root.Second!.First!.Vertical);
        Assert.Equal(4, workspace.Panes.Count);
        Assert.Equal(4, workspace.Panes.Sum(p => p.Feed.Items.Count));
        Assert.Single(workspace.For(FeedGroup.Gift).Feed.Items.Cast<ChatLine>());
        Assert.Single(workspace.For(FeedGroup.SuperChat).Feed.Items.Cast<ChatLine>());
    });

    [Fact]
    public Task AddingAPanelPreservesDisabledGroupsAndProtectsTheSavedLayoutDuringFallback() => host.RunAsync(() =>
    {
        var settings = new AppSettings { ChatLayout = new() };
        settings.SetEventVisible(LiveEventKind.Guard, false);
        settings.SetEventVisible(LiveEventKind.GuardRenew, false);
        var view = Create(settings, new());
        var workspace = view.Workspace;
        Arrange(view, 920);
        Assert.Equal(FeedGroup.All & ~(FeedGroup.Guard | FeedGroup.Interaction), workspace.AvailablePanels);
        Assert.False(workspace.AddPanel(FeedGroup.Guard));
        Assert.True(workspace.AddPanel(FeedGroup.Gift));
        var saved = settings.ChatLayout.Workspace!;
        Assert.True(saved.IsValid());
        Arrange(view, 610);
        Assert.False(workspace.AddPanel(FeedGroup.SuperChat));
        Assert.Same(saved, settings.ChatLayout.Workspace);
        Arrange(view, 920);
        settings.SetEventVisible(LiveEventKind.Guard, true);
        view.Configure(settings, false);
        Assert.Same(workspace.For(FeedGroup.SuperChat), workspace.For(FeedGroup.Guard));
        Assert.True(workspace.IsSeparatePanel(FeedGroup.Gift));
    });

    [Fact]
    public Task ResizingATemporarySplitDoesNotReplaceTheSavedWorkspace() => host.RunAsync(() =>
    {
        AppSettings settings = new() { ChatLayout = new() };
        ChatView view = Create(settings, new());
        Arrange(view, 920);
        Assert.True(view.Workspace.AddPanel(FeedGroup.Gift));
        WorkspaceLayout saved = settings.ChatLayout.Workspace!;

        Arrange(view, 640);
        PaneSplit fallback = Assert.IsType<PaneSplit>(view.PaneHost.Children[0]);
        GridSplitter divider = Assert.IsType<GridSplitter>(fallback.Children[2]);
        fallback.ColumnDefinitions[0].Width = new GridLength(1.4, GridUnitType.Star);
        fallback.UpdateLayout();
        divider.RaiseEvent(new DragCompletedEventArgs(60, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });

        Assert.Same(saved, settings.ChatLayout.Workspace);
        Arrange(view, 920);
        Assert.True(view.Workspace.IsSeparatePanel(FeedGroup.Gift));
        Assert.Equal(3, view.Workspace.Panes.Count);
    });

    [Fact]
    public Task DroppingAtEdgesSplitsAndDividerSavesTheResizedTree() => host.RunAsync(() =>
    {
        var settings = new AppSettings { ChatLayout = new() };
        var view = Create(settings, new());
        Arrange(view, 680);
        var surfaces = Children<PaneSurface>(view).ToArray();
        Assert.Equal(2, surfaces.Length);
        var right = surfaces[1];
        var position = right.Position(new Point(right.ActualWidth / 2, 1));
        Assert.Equal(DockPosition.Top, position);
        var initial = WorkspaceLayout.Create(settings.ChatLayout, 2);
        view.Workspace.Edit(initial.Dock(FeedGroup.Gift, right.Groups, position));
        Arrange(view, 680);
        Assert.Equal(3, view.Workspace.Panes.Count);
        Assert.True(settings.ChatLayout.Workspace!.Root.Second!.Vertical);
        var grid = Assert.IsType<PaneSplit>(view.PaneHost.Children[0]);
        var splitter = Assert.IsType<GridSplitter>(grid.Children[2]);
        grid.ColumnDefinitions[0].Width = new GridLength(2, GridUnitType.Star);
        grid.UpdateLayout();
        splitter.RaiseEvent(new DragCompletedEventArgs(60, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });
        Assert.True(settings.ChatLayout.Workspace.Root.Ratio > .55);
        Arrange(view, 330);
        Assert.Single(view.Workspace.Panes);
        Arrange(view, 680);
        Assert.Equal(3, view.Workspace.Panes.Count);
        Assert.True(view.Feed.ActualWidth > 340);
        view.Workspace.Edit(settings.ChatLayout.Workspace.Dock(FeedGroup.Gift, FeedGroup.Chat, DockPosition.Center));
        Assert.Equal(2, view.Workspace.Panes.Count);
        Assert.Same(view.Feed, view.Workspace.For(FeedGroup.Gift).Feed);
        var options = new SettingsView();
        options.Open(settings, null, true);
        options.Changed += () => view.Configure(settings, compact: false);
        options.SingleColumn.IsChecked = true;
        options.SingleColumn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(view.Workspace.IsSplit);
        options.SplitColumns.IsChecked = true;
        options.SplitColumns.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Same(view.Feed, view.Workspace.For(FeedGroup.Gift).Feed);
        options.PresetPanel.Reset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(new ChatLayout { Columns = 1 }, settings.ChatLayout);
        options.SplitColumns.IsChecked = true;
        options.SplitColumns.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.NotSame(view.Feed, view.Workspace.For(FeedGroup.Gift).Feed);
        Assert.False(settings.IsEventVisible(LiveEventKind.Enter));
        Assert.Equal(3, view.Workspace.Panes.Sum(pane => pane.Feed.Items.Count));
        settings.SetEventVisible(LiveEventKind.Enter, true);
        view.Configure(settings, compact: false);
        Assert.Equal(4, view.Workspace.Panes.Sum(pane => pane.Feed.Items.Count));
    });

    [Fact]
    public Task SplittingOneGiftFromAFloatingGroupKeepsTheOtherFloating() => host.RunAsync(() =>
    {
        var settings = new AppSettings { ChatLayout = new() };
        var view = Create(settings, new());
        var owner = new Window { ShowInTaskbar = false, ShowActivated = false, Content = view };
        try
        {
            Arrange(view, 920);
            var workspace = view.Workspace;
            var initial = WorkspaceLayout.Create(settings.ChatLayout, 2);
            workspace.Edit(initial.Float(FeedGroup.Gift | FeedGroup.SuperChat, 20, 20));
            Assert.True(workspace.AddPanel(FeedGroup.Gift));
            Assert.Equal(FeedGroup.SuperChat, Assert.Single(settings.ChatLayout.Workspace!.Floating).Groups);
            Assert.Equal("SC", Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>()).Title);
            Assert.True(workspace.IsSeparatePanel(FeedGroup.SuperChat));
            Assert.False(workspace.AddPanel(FeedGroup.SuperChat));
            Assert.Equal(4, workspace.Panes.Sum(p => p.Feed.Items.Count));
        }
        finally
        {
            view.Workspace.CloseWindows();
            owner.Close();
        }
    });

    [Fact]
    public async Task ClosingFloatingPaneDocksItWithoutCreatingACopy()
    {
        Window? owner = null;
        ChatView? view = null;
        try
        {
            await host.RunAsync(() =>
            {
                var settings = new AppSettings();
                settings.SwitchPreset("主播");
                settings.SetReadMode(LiveEventKind.Enter, ReadMode.Manual);
                view = Create(settings, new());
                owner = new Window { ShowInTaskbar = false, ShowActivated = false, Content = view };
                Arrange(view, 720);
                var initial = WorkspaceLayout.Create(settings.ChatLayout, 2);
                view.Workspace.Edit(initial.Float(FeedGroup.Gift, 20, 20));
                var floating = Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>());
                var pane = view.Workspace.For(FeedGroup.Gift);
                Assert.NotSame(pane.Feed, view.Feed);
                Assert.Single(pane.Feed.Items.Cast<ChatLine>());
                Assert.Equal(3, view.Workspace.Panes.Count);
                Assert.Equal(3, view.Tabs.All.Unread);
                floating.Close();
            });
            await host.RunAsync(() =>
            {
                Assert.Empty(owner!.OwnedWindows);
                Assert.Equal(2, view!.Workspace.Panes.Count);
                Assert.Same(view.Workspace.For(FeedGroup.SuperChat), view.Workspace.For(FeedGroup.Gift));
                Assert.Equal(4, view.Workspace.Panes.Sum(p => p.Feed.Items.Count));
                Assert.Equal(3, view.Tabs.All.Unread);
            });
        }
        finally { await host.RunAsync(() => owner?.Close()); }
    }

    [Fact]
    public Task LongMessagesInThreePanesOnlyRealizeRowsNearTheViewport() => host.RunAsync(() =>
    {
        var settings = new AppSettings();
        settings.SwitchPreset("主播");
        settings.KeepImportantUnread = true;
        settings.ChatLayout = new ChatLayout { Columns = 3 };
        var timeline = new MessageTimeline();
        var view = new ChatView();
        view.Configure(settings, false);
        view.Attach(101, timeline);
        view.Status(true, true);
        string text = new('夏', 512);
        for (int i = 0; i < 1000; i++)
            timeline.Accept(new LiveMessage(MessageKind.SuperChat, "小夏", text, DateTimeOffset.UnixEpoch, $"sc-{i}"));
        for (int i = 0; i < 500; i++)
            timeline.Accept(i % 4 == 0 ? new LiveMessage(MessageKind.Interaction, "小夏", "关注了主播", DateTimeOffset.UnixEpoch)
                { Event = LiveEventKind.Follow } : new LiveMessage(MessageKind.Chat, "秋", text, DateTimeOffset.UnixEpoch));
        view.Refresh();
        Arrange(view, 962);
        Assert.Equal([375, 1000, 125], view.Workspace.Panes.Select(p => p.Feed.Items.Count));
        foreach (var pane in view.Workspace.Panes)
        {
            Assert.True(VirtualizingPanel.GetIsVirtualizing(pane.Feed));
            Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(pane.Feed));
            var scroll = Children<ScrollViewer>(pane.Feed).First();
            foreach (double position in new[] { 0, .5, 1 })
            {
                scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * position);
                view.UpdateLayout();
                Assert.InRange(Children<ListBoxItem>(pane.Feed).Count(), 1, 40);
                Assert.Same(view.Workspace.Actions, pane.Content.ContextMenu);
            }
        }
    });

    [Fact]
    public Task NarrowCardsLeaveSpaceForTheNameAndTheReadButton() => host.RunAsync(() =>
    {
        var settings = new AppSettings { FontSize = 19, ShowTime = true, ChatLayout = new() };
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        var view = new ChatView();
        view.Configure(settings, true);
        var timeline = new MessageTimeline();
        view.Attach(123, timeline);
        foreach (var kind in new[] { MessageKind.Gift, MessageKind.SuperChat })
            timeline.Accept(new LiveMessage(kind, "夏日演奏会", "花束", DateTimeOffset.Now, Count: 999, Price: 9999.99m));
        view.Refresh();
        Arrange(view, 240);
        Assert.Equal(2, Children<MessageText>(view.Feed).Count());
        Assert.All(Children<MessageText>(view.Feed), text =>
        {
            // SC 的 WrapPanel 按昵称的实际字宽安排行内元素，剩余空间留给整行。
            var row = text.Parent as WrapPanel;
            Assert.True((row?.ActualWidth ?? text.ActualWidth) > 90);
            Assert.True(text.ActualWidth >= 90);
        });
        Assert.All(Children<Button>(view.Feed).Where(b => b.Name == "MarkRead"), button =>
            Assert.True(button.ActualWidth >= 50 && button.ActualHeight >= 32));
    });
}
