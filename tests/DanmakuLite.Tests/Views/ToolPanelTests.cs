using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;
using DanmakuLite.Views;
using DanmakuLite.Views.Captions;
using DanmakuLite.Views.Toolbar;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ToolPanelTests(WpfTestHost host)
{
    private static ChatView Open(AppSettings settings, MessageTimeline timeline)
    {
        settings.ChatLayout = new ChatLayout { Columns = 2 };
        ChatView view = new();
        view.Configure(settings, false);
        view.Attach(101, timeline);
        view.Status(true, true);
        Arrange(view, 1100);
        return view;
    }

    private static void Arrange(ChatView view, int width)
    {
        view.Measure(new Size(width, 510));
        view.Arrange(new Rect(0, 0, width, 510));
        view.UpdateLayout();
    }

    private static MenuItem Tool(ChatView view, FeedGroup id)
    {
        ShortcutBar bar = new();
        bar.PopulatePanelMenu(view.Workspace);
        return bar.PanelMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, id));
    }

    private static void Select(ChatView view, FeedGroup id, string action)
    {
        ContextMenu menu = new();
        view.Workspace.Commands.PopulateCategory(id, menu);
        Click(menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, action)));
    }

    private static void Click(MenuItem item)
    {
        Assert.True(item.IsEnabled);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    private static void Push(MessageTimeline timeline, params RankEntry[] entries) =>
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", entries.FirstOrDefault()?.Name ?? "暂无",
            DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.Rank, Ranking = entries });

    [Theory]
    [InlineData(336, false)]
    [InlineData(1100, true)]
    public Task InlineToolsMoveToTheCurrentLayoutWithoutRestarting(int width, bool split) => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Rank, true);
        settings.SetEventVisible(LiveEventKind.Watched, true);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Arrange(view, width);
        Push(timeline, new(1, "夏"), new(2, "秋"));
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "42", DateTimeOffset.UnixEpoch)
        {
            Event = LiveEventKind.Watched
        });
        view.Refresh();
        int changes = 0;
        view.SubscriptionsEdited += () => changes++;
        view.Workspace.ToggleCaptions += () => changes++;
        TextBlock[] fields = view.StatisticsText.Children.Cast<TextBlock>().ToArray();
        Assert.Same(view.StatisticsText.RankMenu, fields.Single(cell => cell.Text == "高能榜 夏").ContextMenu);
        Assert.Null(fields.Single(cell => cell.Text == "看过 42").ContextMenu);

        ContextMenu menu = view.StatisticsText.RankMenu;
        foreach (FeedGroup id in new[] { FeedGroup.Rank, FeedGroup.Captions })
        {
            view.Workspace.Commands.PopulateTool(id, menu);
            MenuItem command = Assert.Single(menu.Items.OfType<MenuItem>());
            Assert.Equal(split ? "移入独立面板" : "移入独立标签", command.Header);
            Click(command);
            Arrange(view, width);
            Assert.Equal(split, view.Workspace.IsSplit);
            if (id == FeedGroup.Rank)
            {
                Assert.NotNull(view.Workspace.Ranking);
                Assert.Equal(2, view.Workspace.Ranking.Rows.Items.Count);
                Assert.Equal("看过 42", view.StatisticsText.Text);
                Assert.Null(Assert.Single(view.StatisticsText.Children.Cast<TextBlock>()).ContextMenu);
                if (!split)
                {
                    Assert.True(view.Tabs[FeedGroup.Rank].IsChecked);
                }
            }
            else
            {
                Assert.NotNull(view.Workspace.Captions);
                if (!split)
                {
                    Assert.True(view.Tabs[FeedGroup.Captions].IsChecked);
                }
            }
        }
        Assert.Equal(0, changes);
        if (split)
        {
            return;
        }

        WorkspaceLayout? saved = settings.ChatLayout.Workspace;
        view.Workspace.Commands.PopulateTool(FeedGroup.Rank, menu);
        MenuItem existing = Assert.Single(menu.Items.OfType<MenuItem>());
        Assert.Equal("切换到独立标签", existing.Header);
        Click(existing);
        Assert.Same(saved, settings.ChatLayout.Workspace);
        Assert.True(view.Tabs[FeedGroup.Rank].IsChecked);
    });

    [Fact]
    public Task AddingToolsEnablesOnlyTheRankSubscriptionAndLeavesCaptionStartupExplicit() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        ChatView view = Open(settings, new());
        int subscriptions = 0, toggles = 0;
        view.SubscriptionsEdited += () => subscriptions++;
        view.Workspace.ToggleCaptions += () => toggles++;
        Click(Tool(view, FeedGroup.Captions));
        CaptionPane captions = Assert.IsType<CaptionPane>(view.Workspace.Captions);
        Assert.Equal(0, toggles);
        Assert.Equal(0, subscriptions);
        SpeechController speech = new(() => true, (_, _) => throw new InvalidOperationException(),
            (_, _, _) => throw new InvalidOperationException());
        captions.Display(speech, "开启字幕", TranslationMode.Off);
        captions.ToggleAction.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(1, toggles);
        MenuItem addRank = Tool(view, FeedGroup.Rank);
        Assert.Equal("开启高能榜统计", addRank.InputGestureText);
        Click(addRank);
        Assert.True(settings.IsEventVisible(LiveEventKind.Rank));
        Assert.False(settings.IsEventVisible(LiveEventKind.HighEnergy));
        Assert.Equal(1, subscriptions);
        Assert.NotNull(view.Workspace.Ranking);
        Assert.Equal("等待高能榜推送", view.Workspace.Ranking.Hint.Text);
        Assert.NotNull(view.Workspace.Captions);
        Assert.False(Tool(view, FeedGroup.Captions).IsEnabled);
        Assert.False(Tool(view, FeedGroup.Rank).IsEnabled);
        Assert.Equal(2, view.Workspace.Panes.Count);
        Select(view, FeedGroup.Captions, "收起字幕面板");
        Assert.Null(view.Workspace.Captions);
        Assert.NotNull(view.Workspace.Ranking);
        Assert.Equal(1, toggles);
        Assert.Equal(1, subscriptions);
    });

    [Fact]
    public Task RankRowsRefreshBelowTheLeaderAndRespectNicknameVisibilityAndRoomChanges() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Click(Tool(view, FeedGroup.Rank));
        RankPane panel = Assert.IsType<RankPane>(view.Workspace.Ranking);
        Push(timeline, new(1, "小夏"), new(3, "神秘人"));
        view.Refresh();
        Assert.Equal(new[] { new RankEntry(1, "小夏"), new(3, "神秘人") }, panel.Rows.Items.Cast<RankEntry>());
        Assert.Equal(Visibility.Collapsed, panel.Hint.Visibility);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(panel.Rows));
        Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(panel.Rows));
        Push(timeline, new(1, "小夏"), new(2, "小秋"));
        view.Refresh();
        Assert.Equal("小秋", Assert.IsType<RankEntry>(panel.Rows.Items[1]).Name);
        Assert.Empty(view.StatisticsText.Text);
        settings.ShowNickname = false;
        view.Configure(settings, false);
        Assert.Empty(panel.Rows.Items);
        Assert.Equal("已关闭昵称显示", panel.Hint.Text);
        Assert.Equal(Visibility.Visible, panel.Hint.Visibility);
        Assert.Empty(view.StatisticsText.Text);
        settings.ShowNickname = true;
        view.Configure(settings, false);
        Assert.Equal(2, panel.Rows.Items.Count);
        Push(timeline);
        view.Refresh();
        Assert.Empty(panel.Rows.Items);
        Assert.Equal("暂无上榜用户", panel.Hint.Text);
        Push(timeline, new RankEntry(1, "冬"));
        view.Refresh();
        view.Attach(202, new MessageTimeline());
        Assert.Empty(panel.Rows.Items);
        Assert.Equal("等待高能榜推送", panel.Hint.Text);
    });

    [Fact]
    public Task RankCanReturnToTheSummaryOrUnsubscribeWithoutAffectingOtherCounters() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Watched, true);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "42", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.Watched });
        Push(timeline, new(1, "夏"), new(2, "秋"));
        Click(Tool(view, FeedGroup.Rank));
        Assert.Equal("看过 42", view.StatisticsText.Text);
        Assert.NotNull(view.Workspace.Ranking);
        Assert.Equal(2, view.Workspace.Ranking.Rows.Items.Count);
        Select(view, FeedGroup.Rank, "仅在统计栏显示榜首");
        Assert.True(settings.IsEventVisible(LiveEventKind.Rank));
        Assert.Null(view.Workspace.Ranking);
        Assert.Contains("高能榜 夏", view.StatisticsText.Text);
        Assert.DoesNotContain("秋", view.StatisticsText.Text);
        Click(Tool(view, FeedGroup.Rank));
        Select(view, FeedGroup.Rank, "关闭高能榜并停订");
        Assert.False(settings.IsEventVisible(LiveEventKind.Rank));
        Assert.Null(view.Workspace.Ranking);
        Assert.Equal("看过 42", view.StatisticsText.Text);
        Assert.NotNull(settings.ChatLayout.Workspace);
        Assert.False(settings.ChatLayout.Workspace.Contains(FeedGroup.Rank));
    });

    [Fact]
    public Task NarrowWindowsTemporarilyReturnRankToTheSummaryWithoutOverwritingTools() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Click(Tool(view, FeedGroup.Rank));
        Click(Tool(view, FeedGroup.Captions));
        Push(timeline, new(1, "夏"), new(2, "秋"));
        view.Refresh();
        WorkspaceLayout? saved = settings.ChatLayout.Workspace;
        Arrange(view, 336);
        Assert.False(view.Workspace.CanManagePanels);
        Assert.Null(view.Workspace.Captions);
        Assert.Null(view.Workspace.Ranking);
        Assert.Equal("高能榜 夏", view.StatisticsText.Text);
        Arrange(view, 1100);
        Assert.Same(saved, settings.ChatLayout.Workspace);
        Assert.NotNull(view.Workspace.Captions);
        Assert.NotNull(view.Workspace.Ranking);
        Assert.Equal(2, view.Workspace.Ranking.Rows.Items.Count);
        Assert.Equal(Visibility.Collapsed, view.StatisticsBar.Visibility);
    });

    [Fact]
    public Task DetachedRankUsesOneFloatingWindowAndTheSameLiveSnapshot() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Window owner = new()
        { ShowInTaskbar = false, ShowActivated = false, Content = view };
        try
        {
            Arrange(view, 1100);
            Click(Tool(view, FeedGroup.Rank));
            Push(timeline, new RankEntry(1, "夏"));
            view.Refresh();
            Assert.NotNull(settings.ChatLayout.Workspace);
            view.Workspace.Edit(settings.ChatLayout.Workspace.Float(FeedGroup.Rank, 20, 20));
            Assert.Equal("高能榜", Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>()).Title);
            RankPane panel = Assert.IsType<RankPane>(view.Workspace.Ranking);
            Assert.Single(panel.Rows.Items);
            Push(timeline, new(1, "夏"), new(2, "秋"));
            view.Refresh();
            Assert.Equal(2, panel.Rows.Items.Count);
            Assert.Empty(view.StatisticsText.Text);
            Select(view, FeedGroup.Rank, "仅在统计栏显示榜首");
            Assert.Empty(owner.OwnedWindows);
            Assert.Equal("高能榜 夏", view.StatisticsText.Text);
        }
        finally
        {
            view.Workspace.CloseWindows();
            owner.Close();
        }
    });
}
