using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;
using DanmakuLite.Views.Workspace;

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
        if (parent is T element)
        {
            yield return element;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            foreach (T item in Children<T>(VisualTreeHelper.GetChild(parent, i)))
            {
                yield return item;
            }
        }
    }

    private static ChatView Create(AppSettings settings, MessageTimeline timeline)
    {
        settings.SetEventVisible(LiveEventKind.Enter, true);
        ChatView view = new();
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
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.SetReadMode(LiveEventKind.Enter, ReadMode.Manual);
        settings.ChatLayout = new() { Columns = 3 };
        ChatView view = Create(settings, new MessageTimeline());
        MessageWorkspace workspace = view.Workspace;
        foreach ((int width, int expected) in new[] { (336, 1), (640, 2), (920, 3) })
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
        ChatLine line = Assert.IsType<ChatLine>(workspace.For(FeedGroup.Gift).Feed.Items[0]);
        Button markRead = Children<Button>(workspace.For(FeedGroup.Gift).Feed)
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

    private static async Task<ChatView> OpenResizableViewAsync(HwndSource source, MessageTimeline timeline, int width)
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.SetReadMode(LiveEventKind.Enter, ReadMode.Manual);
        settings.ChatLayout = new() { Columns = 3 };
        ChatView view = Create(settings, timeline);
        view.Width = width;
        view.Height = 470;
        source.RootVisual = view;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        return view;
    }

    private static async Task PreviewAsync(ChatView view, int width)
    {
        TaskCompletionSource preview = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void CheckSize(object sender, SizeChangedEventArgs e)
        {
            if (e.NewSize.Width == width)
            {
                preview.TrySetResult();
            }
        }

        view.PaneHost.SizeChanged += CheckSize;
        try
        {
            view.MessageViewport.BeginResize();
            view.Width = width;
            await preview.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(view.MessageViewport.IsResizing);
        }
        finally
        {
            view.PaneHost.SizeChanged -= CheckSize;
        }
    }

    [Fact]
    public Task DraggingPreviewsColumnsAndKeepsIncomingMessagesBeforeRelease() => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Workspace resize") { WindowStyle = 0 });
        MessageTimeline timeline = new();
        ChatView view = await OpenResizableViewAsync(source, timeline, 540);
        MessageWorkspace workspace = view.Workspace;
        MessagePane single = Assert.Single(workspace.Panes);
        int changes = 0;
        workspace.PanelsChanged += () => changes++;

        foreach (int width in new[] { 565, 559, 540 })
        {
            await PreviewAsync(view, width);
            Assert.Same(single, Assert.Single(workspace.Panes));
        }
        view.MessageViewport.FinishResize();
        Assert.Equal(0, changes);

        await PreviewAsync(view, 640);
        Assert.Equal(2, workspace.Panes.Count);
        Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
        MessagePane chat = workspace.For(FeedGroup.Chat);
        await PreviewAsync(view, 850);
        Assert.Same(chat, workspace.For(FeedGroup.Chat));
        Assert.Equal(1, changes);

        await PreviewAsync(view, 920);
        Assert.Equal(3, workspace.Panes.Count);
        timeline.Accept(new LiveMessage(MessageKind.Gift, "小星", "鲜花", DateTimeOffset.UnixEpoch));
        view.Refresh(live: true);
        Assert.Equal(5, workspace.Panes.Sum(pane => pane.Feed.Items.Count));
        Assert.Equal(3, workspace.For(FeedGroup.Gift).Feed.Items.Count);
        view.MessageViewport.FinishResize();
        view.MessageViewport.FinishResize();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal(2, changes);
        Assert.Equal(3, workspace.Panes.Count);
        Assert.Equal(5, workspace.Panes.Sum(pane => pane.Feed.Items.Count));

        view.Width = 640;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal(2, workspace.Panes.Count);
        Assert.Equal(3, changes);
    });

    [Theory]
    [InlineData(520, 568, 1, 2)]
    [InlineData(620, 552, 2, 1)]
    [InlineData(780, 848, 2, 3)]
    [InlineData(900, 832, 3, 2)]
    public Task ReleaseInsideResizeMarginUsesExactWidth(int start, int end, int before, int after) =>
        host.RunTaskAsync(async () =>
        {
            using HwndSource source = new(new HwndSourceParameters("Resize margin") { WindowStyle = 0 });
            ChatView view = await OpenResizableViewAsync(source, new MessageTimeline(), start);
            Assert.Equal(before, view.Workspace.Panes.Count);
            int changes = 0;
            view.Workspace.PanelsChanged += () => changes++;

            await PreviewAsync(view, end);
            Assert.Equal(before, view.Workspace.Panes.Count);
            Assert.Equal(0, changes);
            view.MessageViewport.FinishResize();
            Assert.Equal(after, view.Workspace.Panes.Count);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal(1, changes);
            Assert.Equal(4, view.Workspace.Panes.Sum(pane => pane.Feed.Items.Count));
        });

    [Fact]
    public Task ReturningToATabReusesRowsAndOnlyDisplaysIncomingEventsOnSelection() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.OnDisplay);
        ChatView view = Create(settings, timeline);
        Arrange(view, 385);
        ListBox all = view.Feed;
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Arrange(view, 385);
        ListBox gifts = view.Feed;
        object original = gifts.Items[0];
        object source = gifts.ItemsSource;
        view.TogglePause();
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        Assert.False(view.Paused);
        timeline.Accept(new LiveMessage(MessageKind.Gift, "星星", "花束", DateTimeOffset.UnixEpoch));
        view.Refresh();
        Assert.Equal(1, view.Tabs[FeedGroup.Gift].Unread);
        Assert.Single(gifts.Items);

        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Assert.Same(gifts, view.Feed);
        Assert.Same(source, gifts.ItemsSource);
        Assert.Same(original, gifts.Items[0]);
        Assert.Equal(2, gifts.Items.Count);
        Assert.Equal(0, view.Tabs[FeedGroup.Gift].Unread);
        Assert.False(view.Paused);
        view.Tabs.SelectAll();
        Assert.Same(all, view.Feed);
        Assert.Equal(4, all.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.Feed));
    });

    [Fact]
    public Task TabCacheStaysBoundedAndDropsRowsWhenChangingRoomsOrReadModes() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        ChatView view = Create(settings, new MessageTimeline());
        Arrange(view, 385);
        ListBox first = view.Feed;
        for (int pass = 0; pass < 3; pass++)
        {
            foreach ((FeedGroup group, _) in EventGroup.BuiltIn)
            {
                if ((group & FeedGroup.Messages) != 0)
                {
                    view.Tabs[group].IsChecked = true;
                    Assert.InRange(view.PaneHost.Children.Count, 1, 4);
                    Assert.Single(view.PaneHost.Children.Cast<UIElement>(), item => item.Visibility == Visibility.Visible);
                    Assert.Single(view.Workspace.Panes);
                }
            }
        }

        view.Tabs.SelectAll();
        Assert.NotSame(first, view.Feed);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Silent);
        view.Configure(settings, false);
        Assert.Single(view.PaneHost.Children);
        Assert.False(Assert.IsType<ChatLine>(view.Feed.Items[0]).CanMarkRead);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        view.Attach(202, new MessageTimeline());
        Assert.Empty(view.Feed.Items);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Assert.Empty(view.Feed.Items);
    });

    [Fact]
    public Task OnePaneCanPauseWhileTheOtherStillReceivesMessages() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new()
        { ChatLayout = new() };
        settings.SetEventVisible(LiveEventKind.SuperChatRecall, false);
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.OnDisplay);
        ChatView view = Create(settings, timeline);
        Arrange(view, 650);
        MessagePane right = view.Workspace.For(FeedGroup.Gift);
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
        AppSettings settings = new()
        { ChatLayout = new() };
        ChatView view = Create(settings, new());
        MessageWorkspace workspace = view.Workspace;
        Arrange(view, 336);
        Assert.False(workspace.AddPanel(FeedGroup.SuperChat));
        Arrange(view, 920);
        Assert.True(workspace.IsSeparatePanel(FeedGroup.Chat));
        Assert.False(workspace.CanAddPanel(FeedGroup.Chat));
        Assert.False(workspace.AddPanel(FeedGroup.Gift | FeedGroup.SuperChat));
        Assert.True(workspace.CanAddPanel(FeedGroup.SuperChat));
        Assert.Null(settings.ChatLayout.Workspace);
        Assert.True(workspace.AddPanel(FeedGroup.SuperChat));
        WorkspaceLayout? saved = settings.ChatLayout.Workspace;
        Assert.NotNull(saved);
        Assert.NotNull(saved.Root.Second);
        Assert.False(saved.Root.Second.Vertical);
        Assert.Equal(FeedGroup.SuperChat, saved.Root.Second.Second?.Groups);
        Assert.True(workspace.IsSeparatePanel(FeedGroup.SuperChat));
        Assert.False(workspace.AddPanel(FeedGroup.SuperChat));
        Assert.True(workspace.AddPanel(FeedGroup.Gift));
        Assert.True(settings.ChatLayout.Workspace?.Root.Second?.First?.Vertical);
        Assert.Equal(4, workspace.Panes.Count);
        Assert.Equal(4, workspace.Panes.Sum(p => p.Feed.Items.Count));
        Assert.Single(workspace.For(FeedGroup.Gift).Feed.Items.Cast<ChatLine>());
        Assert.Single(workspace.For(FeedGroup.SuperChat).Feed.Items.Cast<ChatLine>());
    });

    [Fact]
    public Task AddingAPanelPreservesDisabledGroupsAndProtectsTheSavedLayoutDuringFallback() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { ChatLayout = new() };
        settings.SetEventVisible(LiveEventKind.Guard, false);
        settings.SetEventVisible(LiveEventKind.GuardRenew, false);
        ChatView view = Create(settings, new());
        MessageWorkspace workspace = view.Workspace;
        Arrange(view, 920);
        Assert.Equal(FeedGroup.All & ~(FeedGroup.Guard | FeedGroup.Interaction), workspace.AvailablePanels);
        Assert.False(workspace.AddPanel(FeedGroup.Guard));
        Assert.True(workspace.AddPanel(FeedGroup.Gift));
        WorkspaceLayout? saved = settings.ChatLayout.Workspace;
        Assert.NotNull(saved);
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
        WorkspaceLayout? saved = settings.ChatLayout.Workspace;
        Assert.NotNull(saved);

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
    public Task BalancingASubdivisionPreservesTheOuterRatioAndSurvivesReopening() => host.RunAsync(() =>
    {
        AppSettings settings = new() { ChatLayout = new() };
        WorkspaceLayout initial = WorkspaceLayout.Create(settings.ChatLayout, 2);
        PaneNode right = initial.Root.Branches().Second;
        WorkspaceLayout layout = initial.Dock(FeedGroup.Gift, right.Groups, DockPosition.Top);
        layout = layout.Resize(layout.Root, 0.58);
        layout = layout.Resize(layout.Root.Branches().Second, 0.64);
        settings.ChatLayout = settings.ChatLayout with { Workspace = layout };
        ChatView view = Create(settings, new());
        Arrange(view, 880);
        GridSplitter divider = Children<GridSplitter>(view.PaneHost)
            .Single(handle => handle.ResizeDirection == GridResizeDirection.Rows);
        ListBox feed = view.Workspace.For(FeedGroup.Gift).Feed;
        divider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = Control.PreviewMouseDoubleClickEvent
        });
        Arrange(view, 880);
        Assert.Same(feed, view.Workspace.For(FeedGroup.Gift).Feed);
        Assert.Equal(layout.Resize(layout.Root.Branches().Second, 0.5), settings.ChatLayout.Workspace);

        ChatView restored = Create(settings, new());
        Arrange(restored, 880);
        PaneSplit root = Assert.IsType<PaneSplit>(restored.PaneHost.Children[0]);
        PaneSplit nested = Assert.IsType<PaneSplit>(root.Children[1]);
        Assert.Equal(0.58, root.ColumnDefinitions[0].Width.Value, 4);
        Assert.Equal(nested.RowDefinitions[0].ActualHeight, nested.RowDefinitions[2].ActualHeight, 4);
    });

    [Fact]
    public Task DroppingAtEdgesSplitsAndDividerSavesTheResizedTree() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { ChatLayout = new() };
        ChatView view = Create(settings, new());
        Arrange(view, 680);
        PaneSurface[] surfaces = Children<PaneSurface>(view).ToArray();
        Assert.Equal(2, surfaces.Length);
        PaneSurface right = surfaces[1];
        DockPosition position = right.Position(new Point(right.ActualWidth / 2, 1));
        Assert.Equal(DockPosition.Top, position);
        WorkspaceLayout initial = WorkspaceLayout.Create(settings.ChatLayout, 2);
        view.Workspace.Edit(initial.Dock(FeedGroup.Gift, right.Groups, position));
        Arrange(view, 680);
        Assert.Equal(3, view.Workspace.Panes.Count);
        Assert.NotNull(settings.ChatLayout.Workspace?.Root.Second);
        Assert.True(settings.ChatLayout.Workspace.Root.Second.Vertical);
        PaneSplit grid = Assert.IsType<PaneSplit>(view.PaneHost.Children[0]);
        GridSplitter splitter = Assert.IsType<GridSplitter>(grid.Children[2]);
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
        SettingsView options = new();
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
        AppSettings settings = new()
        { ChatLayout = new() };
        ChatView view = Create(settings, new());
        Window owner = new()
        { ShowInTaskbar = false, ShowActivated = false, Content = view };
        try
        {
            Arrange(view, 920);
            MessageWorkspace workspace = view.Workspace;
            WorkspaceLayout initial = WorkspaceLayout.Create(settings.ChatLayout, 2);
            workspace.Edit(initial.Float(FeedGroup.Gift | FeedGroup.SuperChat, 20, 20));
            Assert.True(workspace.AddPanel(FeedGroup.Gift));
            Assert.NotNull(settings.ChatLayout.Workspace);
            Assert.Equal(FeedGroup.SuperChat, Assert.Single(settings.ChatLayout.Workspace.Floating).Groups);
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
                AppSettings settings = new();
                settings.SwitchPreset("主播");
                settings.SetReadMode(LiveEventKind.Enter, ReadMode.Manual);
                view = Create(settings, new());
                owner = new Window { ShowInTaskbar = false, ShowActivated = false, Content = view };
                Arrange(view, 720);
                WorkspaceLayout initial = WorkspaceLayout.Create(settings.ChatLayout, 2);
                view.Workspace.Edit(initial.Float(FeedGroup.Gift, 20, 20));
                FloatingFeedWindow floating = Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>());
                MessagePane pane = view.Workspace.For(FeedGroup.Gift);
                Assert.NotSame(pane.Feed, view.Feed);
                Assert.Single(pane.Feed.Items.Cast<ChatLine>());
                Assert.Equal(3, view.Workspace.Panes.Count);
                Assert.Equal(3, view.Tabs.All.Unread);
                floating.Close();
            });
            await host.RunAsync(() =>
            {
                Assert.NotNull(owner);
                Assert.Empty(owner.OwnedWindows);
                Assert.NotNull(view);
                Assert.Equal(2, view.Workspace.Panes.Count);
                Assert.Same(view.Workspace.For(FeedGroup.SuperChat), view.Workspace.For(FeedGroup.Gift));
                Assert.Equal(4, view.Workspace.Panes.Sum(p => p.Feed.Items.Count));
                Assert.Equal(3, view.Tabs.All.Unread);
            });
        }
        finally
        {
            await host.RunAsync(() => owner?.Close());
        }
    }

    [Fact]
    public Task StreamingFollowsVariableRowsAndKeepsAPausedViewportStill() => host.RunTaskAsync(async () =>
    {
        MessageTimeline timeline = new();
        ChatView view = Create(new AppSettings(), timeline);
        int sequence = 0;
        void AddBatch(int count)
        {
            for (int i = 0; i < count; i++)
            {
                int id = ++sequence;
                MessageKind kind = (id % 5) switch
                {
                    1 => MessageKind.SuperChat,
                    2 => MessageKind.Gift,
                    _ => MessageKind.Chat
                };
                string text = kind == MessageKind.SuperChat ? new string('星', 300)
                    : kind == MessageKind.Gift ? "纸飞机" : "晚上好";
                timeline.Accept(new LiveMessage(kind, "模拟观众", text, DateTimeOffset.UnixEpoch, $"test-{id}"));
            }

            view.Refresh();
        }

        AddBatch(500);
        using HwndSource hwnd = new(new HwndSourceParameters("Message stream")
        {
            WindowStyle = 0,
            Width = 396,
            Height = 476
        });
        hwnd.RootVisual = view;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        ListBox list = view.Feed;
        void VerifyTail()
        {
            Assert.Equal(500, list.Items.Count);
            Assert.Equal($"test-{sequence}", Assert.IsType<ChatLine>(list.Items[^1]).Id);
            ListBoxItem last = Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromIndex(499));
            double edge = last.TranslatePoint(new Point(0, last.ActualHeight), list).Y;
            Assert.InRange(edge, 1, list.ActualHeight + 1);
            Assert.InRange(Children<ListBoxItem>(list).Count(), 1, 40);
        }

        VerifyTail();
        foreach (int size in new[] { 1, 1, 3, 40, 1, 12, 3, 15 })
        {
            AddBatch(size);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            VerifyTail();
        }

        view.TogglePause();
        ScrollViewer scroll = Children<ScrollViewer>(list).First();
        scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * .5);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        object pausedTail = list.Items[^1];
        AddBatch(80);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Same(pausedTail, list.Items[^1]);
        Assert.True(scroll.ScrollableHeight - scroll.VerticalOffset > 1);
        view.TogglePause();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        VerifyTail();
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        AddBatch(300);
        view.Tabs.SelectAll();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Same(list, view.Feed);
        VerifyTail();
    });

    [Fact]
    public Task LongMessagesInThreePanesOnlyRealizeRowsNearTheViewport() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.KeepImportantUnread = true;
        settings.ChatLayout = new ChatLayout { Columns = 3 };
        MessageTimeline timeline = new();
        ChatView view = new();
        view.Configure(settings, false);
        view.Attach(101, timeline);
        view.Status(true, true);
        string text = new('夏', 512);
        for (int i = 0; i < 1000; i++)
        {
            timeline.Accept(new LiveMessage(MessageKind.SuperChat, "小夏", text, DateTimeOffset.UnixEpoch, $"sc-{i}"));
        }

        for (int i = 0; i < 500; i++)
        {
            timeline.Accept(i % 4 == 0
                ? new LiveMessage(MessageKind.Interaction, "小夏", "关注了主播", DateTimeOffset.UnixEpoch)
                { Event = LiveEventKind.Follow }
                : new LiveMessage(MessageKind.Chat, "秋", text, DateTimeOffset.UnixEpoch));
        }

        view.Refresh();
        Arrange(view, 962);
        Assert.Equal([375, 1000, 125], view.Workspace.Panes.Select(p => p.Feed.Items.Count));
        foreach (MessagePane pane in view.Workspace.Panes)
        {
            Assert.True(VirtualizingPanel.GetIsVirtualizing(pane.Feed));
            Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(pane.Feed));
            ScrollViewer scroll = Children<ScrollViewer>(pane.Feed).First();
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
        AppSettings settings = new()
        { FontSize = 19, ShowTime = true, ChatLayout = new() };
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        ChatView view = new();
        view.Configure(settings, true);
        MessageTimeline timeline = new();
        view.Attach(123, timeline);
        foreach (MessageKind kind in new[] { MessageKind.Gift, MessageKind.SuperChat })
        {
            timeline.Accept(new LiveMessage(kind, "夏日演奏会", "花束", DateTimeOffset.Now, Count: 999, Price: 9999.99m));
        }

        view.Refresh();
        Arrange(view, 240);
        Assert.Equal(2, Children<MessageText>(view.Feed).Count());
        Assert.All(Children<MessageText>(view.Feed), text =>
        {
            // SC 的 WrapPanel 按昵称的实际字宽安排行内元素，剩余空间留给整行。
            WrapPanel? row = text.Parent as WrapPanel;
            Assert.True((row?.ActualWidth ?? text.ActualWidth) > 90);
            Assert.True(text.ActualWidth >= 90);
        });
        Assert.All(Children<Button>(view.Feed).Where(b => b.Name == "MarkRead"), button =>
            Assert.True(button.ActualWidth >= 50 && button.ActualHeight >= 32));
    });
}
