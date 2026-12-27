using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class PanelCommandsTests(WpfTestHost host)
{
    private static ChatView Open(AppSettings settings, MessageTimeline timeline)
    {
        settings.ChatLayout = new ChatLayout { Columns = 2 };
        ChatView view = new();
        view.Configure(settings, false);
        view.Attach(123, timeline);
        view.Status(true, true);
        Layout(view);
        return view;
    }

    private static void Layout(ChatView view, int width = 1100)
    {
        view.Measure(new Size(width, 580));
        view.Arrange(new Rect(0, 0, width, 580));
        view.UpdateLayout();
        view.Refresh();
    }

    private static IEnumerable<PaneSurface> Surfaces(DependencyObject root)
    {
        if (root is PaneSurface surface)
        {
            yield return surface;
            yield break;
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (PaneSurface child in Surfaces(VisualTreeHelper.GetChild(root, i)))
            {
                yield return child;
            }
        }
    }

    private static void Click(ItemCollection items, string startsWith)
    {
        MenuItem item = Assert.Single(items.OfType<MenuItem>(), i => ((string)i.Header).StartsWith(startsWith));
        Assert.True(item.IsEnabled);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    private static void Send(MessageTimeline timeline)
    {
        timeline.Accept(new LiveMessage(MessageKind.Gift, "春", "星星", DateTimeOffset.UnixEpoch, "gift"));
        timeline.Accept(new LiveMessage(MessageKind.Chat, "夏", "晚上好", DateTimeOffset.UnixEpoch, "chat"));
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "秋", "进入了直播间", DateTimeOffset.UnixEpoch, "guard")
        { Event = LiveEventKind.GuardEntry });
    }

    [Fact]
    public Task SharedGroupsReuseTheSameLineAndOnlyCountEachMessageOnce() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        MessageWorkspace workspace = view.Workspace;
        FeedGroup id = EventGroup.NextId([]);
        workspace.Commands.SaveGroup(new(id, "要感谢", [LiveEventKind.Gift, LiveEventKind.GuardEntry]), true);
        Send(timeline);
        Layout(view);
        Assert.True(workspace.IsSeparatePanel(id));
        MessagePane original = workspace.For(FeedGroup.Gift);
        MessagePane custom = workspace.For(id);
        Assert.Equal(["gift", "guard"], custom.Feed.Items.Cast<ChatLine>().Select(item => item.Id));
        Assert.Same(custom.Feed.Items[0], original.Feed.Items[0]);
        Assert.Equal(2, view.Tabs.All.Unread);
        Assert.Equal(2, original.UnreadCount);
        Assert.Equal(2, custom.UnreadCount);
        PaneSurface surface = Surfaces(view).Single(s => s.Groups == id);
        Assert.Equal("要感谢", surface.Title);
        surface.MarkPaneRead.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Layout(view);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.Equal(0, original.UnreadCount);
        Assert.All(custom.Feed.Items.Cast<ChatLine>(), item => Assert.True(item.IsMarkedRead));
        view.TogglePause();
        timeline.Accept(new LiveMessage(MessageKind.Gift, "冬", "小花", DateTimeOffset.UnixEpoch, "next"));
        Layout(view);
        Assert.Equal("↓  1 条新消息", view.Jump.Content);
        view.TogglePause();

        Assert.NotNull(settings.ChatLayout.Workspace);
        workspace.Edit(settings.ChatLayout.Workspace.Dock(id, FeedGroup.Gift, DockPosition.Center));
        Layout(view);
        Assert.Same(workspace.For(FeedGroup.Gift), workspace.For(id));
        Assert.Equal(3, workspace.For(id).Feed.Items.Count);
        Layout(view, 350);
        Assert.Equal(4, view.Feed.Items.Count);
        Assert.Single(view.Feed.Items.Cast<ChatLine>(), line => line.Id == "gift");
    });

    [Fact]
    public Task MovingAnEventOutOfItsOriginalGroupUpdatesSingleTabsAndKeepsOtherCopies() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        MessageWorkspace workspace = view.Workspace;
        FeedGroup a = EventGroup.NextId([]);
        workspace.Commands.SaveGroup(new(a, "支持", [LiveEventKind.Gift]), true);
        FeedGroup b = EventGroup.NextId(settings.ChatLayout.Groups);
        workspace.Commands.SaveGroup(new(b, "新分组", [LiveEventKind.Gift], false), true);
        Send(timeline);
        Layout(view);
        Assert.False(workspace.AvailablePanels.HasFlag(FeedGroup.Gift));
        Assert.Equal(2, view.Tabs.All.Unread);
        Assert.Single(workspace.For(a).Feed.Items);
        Assert.Single(workspace.For(b).Feed.Items);
        Layout(view, 340);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Gift].Visibility);
        RadioButton tab = view.Tabs.Strip.Children.OfType<RadioButton>().Single(button => Equals(button.Tag, b));
        Assert.Equal(1, ((DanmakuLite.Controls.MessageTab)tab).Unread);
        tab.IsChecked = true;
        Layout(view, 340);
        Assert.Equal("gift", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        view.Tabs.All.IsChecked = true;
        Layout(view);
        workspace.Commands.SaveGroup(new(b, "改名", [LiveEventKind.GuardEntry], false), false);
        Layout(view);
        Assert.True(workspace.AvailablePanels.HasFlag(FeedGroup.Gift));
        Assert.Equal("guard", Assert.Single(workspace.For(b).Feed.Items.Cast<ChatLine>()).Id);
        workspace.Commands.DeleteGroup(a);
        workspace.Commands.DeleteGroup(b);
        Layout(view);
        Assert.Empty(settings.ChatLayout.Groups);
        Assert.NotNull(settings.ChatLayout.Workspace);
        Assert.True(settings.ChatLayout.Workspace.IsValid());
        Assert.True(settings.IsEventVisible(LiveEventKind.Gift));
        Assert.Equal(3, workspace.Panes.Sum(pane => pane.Feed.Items.Count));
    });

    [Fact]
    public Task CategoryCanBeDisabledThenReactivatedWithoutChangingOtherModesOrReadingRules() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.SetReadMode(LiveEventKind.SuperChatRecall, ReadMode.Manual);
        ChatView view = Open(settings, new());
        MessageWorkspace workspace = view.Workspace;
        ContextMenu menu = new();
        workspace.Commands.PopulateCategory(FeedGroup.SuperChat, menu);
        Click(menu.Items, "关闭分类并停订 2 项");
        Assert.False(settings.IsEventVisible(LiveEventKind.SuperChat));
        Assert.False(settings.IsEventVisible(LiveEventKind.SuperChatRecall));
        Assert.True(settings.IsEventVisible(LiveEventKind.Gift));
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.SuperChat].Visibility);
        workspace.Commands.Populate(menu);
        MenuItem sc = Assert.Single(menu.Items.OfType<MenuItem>(), item => Equals(item.Tag, FeedGroup.SuperChat));
        Click(sc.Items, "开启全部 2 项并添加面板");
        Layout(view);
        Assert.True(workspace.IsSeparatePanel(FeedGroup.SuperChat));
        Assert.True(settings.IsEventVisible(LiveEventKind.SuperChat));
        Assert.True(settings.IsEventVisible(LiveEventKind.SuperChatRecall));
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.SuperChatRecall));
        settings.SwitchPreset("观众");
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.SuperChatRecall));
        Assert.Null(settings.ChatLayout.Workspace);
    });

    [Fact]
    public Task AddingOneSelectedEventWorksFromAnEmptyWorkspaceAndLastRemovalIsRecoverable() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        foreach (LiveEventKind kind in Enum.GetValues<LiveEventKind>())
        {
            settings.SetEventVisible(kind, false);
        }

        ChatView view = Open(settings, new());
        MessageWorkspace workspace = view.Workspace;
        Assert.True(workspace.CanManagePanels);
        Assert.False(workspace.IsSplit);
        ContextMenu menu = new();
        workspace.Commands.Populate(menu);
        MenuItem entry = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, FeedGroup.Entrance));
        Click(entry.Items, "大航海进场");
        Assert.Equal([LiveEventKind.GuardEntry], Enum.GetValues<LiveEventKind>().Where(settings.IsEventVisible));
        FeedGroup id = EventGroup.NextId([]);
        workspace.Commands.SaveGroup(new(id, "舰长", [LiveEventKind.GuardEntry], false), false);
        Layout(view);
        Assert.True(workspace.IsSeparatePanel(id));
        workspace.Commands.PopulateCategory(id, menu);
        Click(menu.Items, "关闭分类");
        Assert.Equal(FeedGroup.None, workspace.AvailablePanels);
        Assert.True(workspace.CanManagePanels);
        Assert.Single(settings.ChatLayout.Groups);
    });

    [Fact]
    public Task SingleColumnCanOpenAndCloseBothToolsFromTheSameMenu() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        ChatView view = new();
        view.Configure(settings, false);
        Layout(view, 330);
        ContextMenu menu = new();
        PanelCommands actions = view.Workspace.Commands;
        actions.Populate(menu);
        Click(menu.Items, "高能榜");
        Assert.True(view.Tabs[FeedGroup.Rank].IsChecked);
        Assert.True(settings.IsEventVisible(LiveEventKind.Rank));
        Assert.NotNull(view.Workspace.Ranking);
        Assert.Equal(Visibility.Collapsed, view.EmptyHint.Visibility);
        actions.Populate(menu);
        Click(menu.Items, "字幕");
        Assert.True(view.Tabs[FeedGroup.Captions].IsChecked);
        Assert.NotNull(view.Workspace.Captions);
        Assert.Null(view.Workspace.Ranking);
        actions.PopulateCategory(FeedGroup.Captions, menu);
        Click(menu.Items, "关闭字幕标签");
        Assert.True(view.Tabs.All.IsChecked);
        Assert.Null(view.Workspace.Captions);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Captions].Visibility);
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Rank].Visibility);
        Assert.Equal(1, settings.ChatLayout.Columns);
        Assert.False(view.Workspace.IsSplit);
    });

    [Fact]
    public Task ViewerCanAddAnUnreadTabAndMarkOnlyItsSharedEventsAsRead() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.Manual);
        ChatView view = new();
        MessageTimeline timeline = new();
        view.Configure(settings, false);
        view.Attach(123, timeline);
        Layout(view, 330);
        FeedGroup id = EventGroup.NextId([]);
        PanelCommands actions = view.Workspace.Commands;
        actions.SaveGroup(new(id, "礼物与关注", [LiveEventKind.Gift, LiveEventKind.Follow]), true);
        Send(timeline);
        Layout(view, 330);
        Assert.True(settings.IsEventVisible(LiveEventKind.Follow));
        Assert.Equal("gift", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        Assert.Equal(2, view.Tabs.All.Unread);
        Assert.Equal(1, view.Tabs[FeedGroup.Gift].Unread);
        view.MarkCurrentRead();
        Assert.Equal(1, view.Tabs.All.Unread);
        Assert.Equal(0, view.Tabs[FeedGroup.Gift].Unread);
        Assert.Equal(1, view.Tabs[FeedGroup.Chat].Unread);
        actions.DeleteGroup(id);
        Assert.True(view.Tabs.All.IsChecked);
        Assert.True(settings.IsEventVisible(LiveEventKind.Follow));
        Assert.Equal(2, view.Feed.Items.Count);
    });
}
