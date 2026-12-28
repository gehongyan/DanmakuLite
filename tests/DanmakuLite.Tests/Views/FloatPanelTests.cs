using System.Windows;
using System.Windows.Controls;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Views;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class FloatPanelTests(WpfTestHost host)
{
    private static void Arrange(FrameworkElement element, int width, int height = 510)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    [Fact]
    public async Task MenuFloatsGiftOnceAndClosingReturnsItToItsGroup()
    {
        Window? owner = null;
        ChatView? view = null;
        AppSettings settings = new()
        { ChatLayout = new ChatLayout() };
        try
        {
            await host.RunAsync(() =>
            {
                MessageTimeline timeline = new();
                view = new ChatView();
                owner = new Window { Content = view, ShowInTaskbar = false, ShowActivated = false };
                view.Configure(settings, false);
                view.Attach(101, timeline);
                view.Status(true, true);
                timeline.Accept(new LiveMessage(MessageKind.Gift, "小夏", "星星", DateTimeOffset.UnixEpoch));
                Arrange(view, 920);
                MessageWorkspace workspace = view.Workspace;
                ContextMenu menu = new();
                workspace.Commands.PopulateCategory(FeedGroup.Gift, menu);
                MenuItem item = Assert.Single(menu.Items.OfType<MenuItem>(), i => Equals(i.Header, "拆为独立窗口"));
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

                Assert.NotNull(settings.ChatLayout.Workspace);
                Assert.Equal(FeedGroup.Gift, Assert.Single(settings.ChatLayout.Workspace.Floating).Groups);
                Assert.False(workspace.CanFloatPanel(FeedGroup.Gift));
                Assert.False(workspace.FloatPanel(FeedGroup.Gift));
                Assert.Single(workspace.For(FeedGroup.Gift).Feed.Items);
                Assert.Equal(1, workspace.Panes.Sum(p => p.Feed.Items.Count));
                FloatingFeedWindow window = Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>());
                Assert.Equal("礼物", window.Title);
                window.Close();
            });
            await host.RunAsync(() =>
            {
                Assert.NotNull(owner);
                Assert.Empty(owner.OwnedWindows);
                Assert.NotNull(settings.ChatLayout.Workspace);
                Assert.Empty(settings.ChatLayout.Workspace.Floating);
                Assert.NotNull(view);
                MessageWorkspace workspace = view.Workspace;
                Assert.Same(workspace.For(FeedGroup.SuperChat), workspace.For(FeedGroup.Gift));
                Assert.Equal(1, workspace.Panes.Sum(p => p.Feed.Items.Count));
                Assert.True(workspace.CanFloatPanel(FeedGroup.Gift));
            });
        }
        finally
        {
            await host.RunAsync(() => owner?.Close());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InlineToolsCanFloatAndReturnEvenWhenNoExtraPaneFits(bool rank)
    {
        Window? owner = null;
        ChatView? view = null;
        FeedGroup group = rank ? FeedGroup.Rank : FeedGroup.Captions;
        AppSettings settings = new()
        { ChatLayout = new ChatLayout() };
        settings.SetEventVisible(LiveEventKind.Rank, rank);
        try
        {
            await host.RunAsync(() =>
            {
                view = new ChatView();
                owner = new Window { Content = view, ShowInTaskbar = false, ShowActivated = false };
                view.Configure(settings, false);
                Arrange(view.PaneHost, 600, 180);
                MessageWorkspace workspace = view.Workspace;
                Assert.False(workspace.CanAddPanel(group));
                Assert.True(workspace.FloatPanel(group));
                Assert.NotNull(settings.ChatLayout.Workspace);
                Assert.Equal(group, Assert.Single(settings.ChatLayout.Workspace.Floating).Groups);
                Assert.False(workspace.CanFloatPanel(group));
                FloatingFeedWindow window = Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>());
                Assert.Equal(rank ? "高能榜" : "字幕", window.Title);
                window.Close();
            });
            await host.RunAsync(() =>
            {
                Assert.NotNull(owner);
                Assert.Empty(owner.OwnedWindows);
                Assert.NotNull(settings.ChatLayout.Workspace);
                Assert.False(settings.ChatLayout.Workspace.Contains(group));
                Assert.Equal(rank, settings.IsEventVisible(LiveEventKind.Rank));
                Assert.NotNull(view);
                Assert.Null(view.Workspace.Captions);
                Assert.Null(view.Workspace.Ranking);
            });
        }
        finally
        {
            await host.RunAsync(() => owner?.Close());
        }
    }

    [Fact]
    public Task ResizePreviewsKeepFloatingGiftsStableAndRestoreTheSavedLayout() => host.RunAsync(() =>
    {
        ChatView view = new();
        Window owner = new() { Content = view, ShowInTaskbar = false, ShowActivated = false };
        MessageWorkspace workspace = view.Workspace;
        try
        {
            AppSettings settings = new() { ChatLayout = new ChatLayout() };
            MessageTimeline timeline = new();
            view.Configure(settings, false);
            view.Attach(101, timeline);
            timeline.Accept(new LiveMessage(MessageKind.Gift, "模拟观众", "鲜花", DateTimeOffset.UnixEpoch));
            Arrange(view, 920);
            Assert.True(workspace.FloatPanel(FeedGroup.Gift));
            ChatLayout saved = settings.ChatLayout;
            int edits = 0;
            workspace.LayoutEdited += _ => edits++;
            FloatingFeedWindow window = Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>());
            object gift = workspace.For(FeedGroup.Gift).Feed.Items[0];

            foreach (int width in new[] { 552, 568, 552 })
            {
                workspace.SetViewportSize(new Size(width, 450), preview: true);
                Assert.Same(window, Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>()));
            }

            workspace.SetViewportSize(new Size(540, 450), preview: true);
            Assert.Empty(owner.OwnedWindows);
            Assert.Same(gift, Assert.Single(workspace.Panes).Feed.Items[0]);
            workspace.SetViewportSize(new Size(568, 450), preview: true);
            Assert.Empty(owner.OwnedWindows);
            workspace.SetViewportSize(new Size(568, 450));
            Assert.Equal("礼物", Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>()).Title);
            Assert.Same(gift, workspace.For(FeedGroup.Gift).Feed.Items[0]);
            Assert.Single(workspace.Panes.SelectMany(pane => pane.Feed.Items.Cast<object>()));
            Assert.Same(saved, settings.ChatLayout);
            Assert.Equal(0, edits);
        }
        finally
        {
            workspace.CloseWindows();
            owner.Close();
        }
    });

    [Fact]
    public Task InvalidOrHiddenSourcesAndSingleColumnNeverOverwriteSavedPanels() => host.RunAsync(() =>
    {
        ChatView view = new();
        AppSettings settings = new()
        { ChatLayout = new ChatLayout() };
        MessageWorkspace workspace = view.Workspace;
        view.Configure(settings, false);
        Arrange(view, 920);
        Assert.False(workspace.CanFloatPanel(FeedGroup.Gift));
        Window owner = new()
        { Content = view, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            Arrange(view, 920);
            Assert.False(workspace.CanFloatPanel(FeedGroup.Gift | FeedGroup.Chat));
            Assert.False(workspace.CanFloatPanel(FeedGroup.Rank));
            Assert.False(workspace.CanFloatPanel(FeedGroup.Entrance));
            Assert.True(workspace.FloatPanel(FeedGroup.Gift));
            WorkspaceLayout? saved = settings.ChatLayout.Workspace;
            Arrange(view, 330);
            Assert.Empty(owner.OwnedWindows);
            Assert.False(workspace.FloatPanel(FeedGroup.Chat));
            Assert.Same(saved, settings.ChatLayout.Workspace);
            Arrange(view, 920);
            Assert.Equal("礼物", Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>()).Title);
        }
        finally
        {
            workspace.CloseWindows();
            owner.Close();
        }
    });
}
