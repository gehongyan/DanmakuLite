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
using DanmakuLite.Views.Messages;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class PresetChatTests(WpfTestHost host)
{
    private static ChatView Open(AppSettings settings, MessageTimeline timeline)
    {
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        view.LayoutEdited += layout => settings.ChatLayout = layout;
        view.ShowComposerChanged += show => settings.ShowComposer = show;
        view.OnlyUnreadChanged += value => settings.OnlyUnread = value;
        Layout(view);
        return view;
    }

    private static void Layout(ChatView view, int width = 720)
    {
        view.Refresh();
        view.Measure(new Size(width, 460));
        view.Arrange(new Rect(0, 0, width, 460));
        view.UpdateLayout();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : FrameworkElement
    {
        if (parent is T item)
        {
            yield return item;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            foreach (T child in Descendants<T>(VisualTreeHelper.GetChild(parent, i)))
            {
                yield return child;
            }
        }
    }

    private static void Click(Button button)
    {
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static LiveMessage Message(MessageKind kind, string id, LiveEventKind? activity = null) =>
        new(kind, "小夏", "晚上好", DateTimeOffset.UnixEpoch, id) { Event = activity };

    [Fact]
    public Task SplitWorkspaceReclaimsTheWholeTabRowAndRestoresItInSingleColumn() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        ChatView view = Open(settings, new MessageTimeline());
        double singleHeight = view.Messages.ActualHeight;
        List<bool> transitions = [];
        view.SplitChanged += () => transitions.Add(view.Workspace.IsSplit);
        Assert.Equal(Visibility.Visible, view.Tabs.Visibility);

        settings.ChatLayout = new ChatLayout { Columns = 2 };
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
        Assert.Equal(singleHeight + view.Tabs.Height, view.Messages.ActualHeight);
        settings.ChatLayout = new ChatLayout { Columns = 3 };
        view.Configure(settings, compact: false);
        Layout(view, 920);
        Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
        Assert.Equal([true], transitions);

        Layout(view, 336);
        Assert.Equal(Visibility.Visible, view.Tabs.Visibility);
        Layout(view);
        Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
        settings.ChatLayout = new ChatLayout { Columns = 1 };
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Equal(Visibility.Visible, view.Tabs.Visibility);
        Assert.Equal([true, false, true, false], transitions);
    });

    [Theory]
    [InlineData(LiveEventKind.Mirror)]
    [InlineData(LiveEventKind.EmoticonChat)]
    [InlineData(LiveEventKind.GuardEmoticonChat)]
    public Task TabsFollowTheirEventSourcesAndSelectedCategoryFallsBackToAll(LiveEventKind source) =>
        host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Layout(view, 336);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        timeline.Accept(Message(MessageKind.Gift, "gift"));
        foreach (LiveEventKind kind in Enum.GetValues<LiveEventKind>())
        {
            settings.SetEventVisible(kind, kind == source || kind is LiveEventKind.Online or LiveEventKind.GuardRenew);
        }

        view.Configure(settings, false);
        Layout(view);
        Assert.True(view.Tabs.All.IsChecked);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Gift].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.SuperChat].Visibility);
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Chat].Visibility);
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Guard].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Interaction].Visibility);
        Assert.Equal([FeedGroup.Chat, FeedGroup.Guard], view.Workspace.Panes.Select(p => p.Groups));
        timeline.Accept(Message(MessageKind.Chat, "other"));
        timeline.Accept(Message(MessageKind.Chat, "selected", source));
        Layout(view);
        Assert.Equal("selected", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        settings.SetEventVisible(source, false);
        settings.SetEventVisible(LiveEventKind.GuardRenew, false);
        view.Configure(settings, false);
        Layout(view);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Guard].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Interaction].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Chat].Visibility);
        Assert.Equal("请在设置中开启直播事件", view.EmptyHint.Text);
        Assert.False(view.Workspace.IsSplit);
        Assert.Equal(Visibility.Visible, view.Tabs.Visibility);
        Assert.Equal(0, view.Tabs.All.Unread);
        settings.SetEventVisible(LiveEventKind.SuperChatRecall, true);
        settings.SetEventVisible(LiveEventKind.Gift, true);
        view.Configure(settings, false);
        Layout(view);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Interaction].Visibility);
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Gift].Visibility);
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.SuperChat].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
        Assert.Equal("gift", Assert.Single(view.Workspace.For(FeedGroup.Gift).Feed.Items.Cast<ChatLine>()).Id);
    });

    [Fact]
    public Task StreamerLeavesOnlyManualKindsUnreadInTheirOwnTabs() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Chat, "chat"));
        timeline.Accept(Message(MessageKind.Chat, "emote", LiveEventKind.EmoticonChat));
        timeline.Accept(Message(MessageKind.Chat, "guard-chat", LiveEventKind.GuardChat));
        timeline.Accept(Message(MessageKind.Chat, "guard-emote", LiveEventKind.GuardEmoticonChat));
        timeline.Accept(Message(MessageKind.Gift, "gift"));
        timeline.Accept(Message(MessageKind.SuperChat, "sc"));
        timeline.Accept(Message(MessageKind.Interaction, "guard", LiveEventKind.Guard));
        timeline.Accept(Message(MessageKind.Interaction, "renew", LiveEventKind.GuardRenew));
        timeline.Accept(Message(MessageKind.Interaction, "member", LiveEventKind.GuardEntry) with { UserId = 10 });
        timeline.Accept(Message(MessageKind.Interaction, "guest", LiveEventKind.Enter) with { UserId = 11 });
        timeline.Accept(Message(MessageKind.Interaction, "effect", LiveEventKind.EntryEffect) with { UserId = 12 });
        timeline.Accept(Message(MessageKind.Interaction, "follow", LiveEventKind.Follow));
        Layout(view);

        Assert.Equal(5, view.Tabs.All.Unread);
        Assert.Equal(0, view.Tabs[FeedGroup.Chat].Unread);
        Assert.Equal(["chat", "emote", "guard-chat", "guard-emote"],
            view.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        Assert.All(view.Feed.Items.Cast<ChatLine>(), line => Assert.False(line.CanMarkRead));
        Assert.Equal(1, view.Tabs[FeedGroup.Gift].Unread);
        Assert.Equal(1, view.Tabs[FeedGroup.SuperChat].Unread);
        Assert.Equal(2, view.Tabs[FeedGroup.Guard].Unread);
        Assert.Equal(1, view.Tabs[FeedGroup.Entrance].Unread);
        Assert.Equal(0, view.Tabs[FeedGroup.Interaction].Unread);
        view.ToggleUnreadFilter();
        Layout(view);
        Assert.Empty(view.Feed.Items);
        Assert.Equal(["gift", "sc", "guard", "renew", "member"],
            view.Workspace.For(FeedGroup.Gift).Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        view.MarkCurrentRead();
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.All(view.Workspace.Panes, pane => Assert.Empty(pane.Feed.Items));
    });

    [Fact]
    public Task StreamerReadsGuardTextAndEmotesOnlyWhenTheirTabIsDisplayed() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Layout(view, 336);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        timeline.Accept(Message(MessageKind.Chat, "guard-chat", LiveEventKind.GuardChat));
        timeline.Accept(Message(MessageKind.Chat, "guard-emote", LiveEventKind.GuardEmoticonChat));
        Layout(view, 336);
        Assert.Equal(2, view.Tabs[FeedGroup.Chat].Unread);
        Assert.Equal(2, view.Tabs.All.Unread);

        view.Tabs[FeedGroup.Chat].IsChecked = true;
        Layout(view, 336);
        Assert.Equal(["guard-chat", "guard-emote"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        Assert.All(view.Feed.Items.Cast<ChatLine>(), line => Assert.False(line.CanMarkRead));
        Assert.Equal(0, view.Tabs[FeedGroup.Chat].Unread);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.False(view.HasReadAction);
    });

    [Fact]
    public Task BulkActionOnlyOccupiesSpaceForManualEventsOrActualUnreadInEachScope() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        PaneSurface chat = Descendants<PaneSurface>(view).Single(s => s.Groups == FeedGroup.Chat);
        PaneSurface support = Descendants<PaneSurface>(view).Single(s => s.Groups.HasFlag(FeedGroup.Gift));
        Assert.Equal(Visibility.Collapsed, chat.MarkPaneRead.Visibility);
        settings.SetReadMode(LiveEventKind.GuardChat, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.GuardEmoticonChat, ReadMode.Manual);
        view.Configure(settings, false);
        Layout(view);
        Assert.Equal(Visibility.Visible, chat.MarkPaneRead.Visibility);
        Assert.False(chat.MarkPaneRead.IsEnabled);
        settings.SetReadMode(LiveEventKind.GuardChat, null);
        view.Configure(settings, false);
        Layout(view);
        Assert.Equal(Visibility.Visible, chat.MarkPaneRead.Visibility);
        settings.SetReadMode(LiveEventKind.GuardEmoticonChat, null);
        view.Configure(settings, false);
        Layout(view);
        Assert.Equal(Visibility.Collapsed, chat.MarkPaneRead.Visibility);
        Assert.Equal(Visibility.Visible, support.MarkPaneRead.Visibility);
        Layout(view, 336);
        Assert.True(view.HasReadAction);
        Assert.False(view.CanMarkCurrentRead);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        Assert.False(view.HasReadAction);
        view.TogglePause();
        timeline.Accept(Message(MessageKind.Chat, "message"));
        Layout(view, 336);
        Assert.True(view.Paused);
        Assert.True(view.HasReadAction);
        Assert.True(view.CanMarkCurrentRead);
        view.MarkCurrentRead();
        Assert.False(view.HasReadAction);
        Assert.False(view.CanMarkCurrentRead);
        settings.SetEventVisible(LiveEventKind.Mirror, false);
        settings.SetReadMode(LiveEventKind.Mirror, ReadMode.Manual);
        view.Configure(settings, false);
        Assert.False(view.HasReadAction);
        settings.SetEventVisible(LiveEventKind.Mirror, true);
        view.Configure(settings, false);
        Assert.True(view.HasReadAction);
        view.Tabs.All.IsChecked = true;
        Layout(view);
        chat = Descendants<PaneSurface>(view).Single(s => s.Groups == FeedGroup.Chat);
        Assert.Equal(Visibility.Visible, chat.MarkPaneRead.Visibility);
        settings.SetReadMode(LiveEventKind.Mirror, ReadMode.Silent);
        view.Configure(settings, false);
        Layout(view);
        Assert.Equal(Visibility.Collapsed, chat.MarkPaneRead.Visibility);
    });

    [Fact]
    public Task PinningTheMiddleRowKeepsTheOriginalInPlaceAndSharesItsStateWithTheStrip() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        ReadOnlySpan<string> chatIds = ["first", "middle", "last"];
        foreach (string id in chatIds)
        {
            timeline.Accept(Message(MessageKind.Chat, id));
        }

        Layout(view);
        ChatLine original = Assert.IsType<ChatLine>(view.Feed.Items[1]);
        Click(Descendants<Button>(view.Feed).Single(button => button.Name == "PinMessage"
            && button.DataContext is ChatLine { Id: "middle" }));
        Layout(view);
        Assert.Equal(["first", "middle", "last"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        Assert.Same(original, view.Feed.Items[1]);
        Assert.Same(original, Assert.Single(view.Workspace.For(FeedGroup.Chat).Pinned));
        Assert.True(original.IsPinned);
        PinnedStrip strip = Assert.Single(Descendants<PinnedStrip>(view));
        Assert.Equal("已置顶 1 条", strip.CountLabel.Text);
        Click(Descendants<Button>(strip).Single(button => button.Name == "Unpin"));
        Layout(view);
        Assert.Empty(timeline.ReadPinned());
        Assert.False(original.IsPinned);
        Assert.Same(original, view.Feed.Items[1]);
        Assert.Equal(["first", "middle", "last"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
    });

    [Fact]
    public Task PinnedMessagesSurviveReadsModeChangesAndSuperChatRecallUntilLeavingTheRoom() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Gift, "gift"));
        timeline.Accept(Message(MessageKind.SuperChat, "sc"));
        Layout(view);
        MessagePane right = view.Workspace.For(FeedGroup.Gift);
        ReadOnlySpan<string> messageIds = ["gift", "sc"];
        foreach (string id in messageIds)
        {
            Click(Descendants<Button>(right.Feed).Single(button =>
                button.Name == "PinMessage" && button.DataContext is ChatLine line && line.Id == id));
            Layout(view);
        }
        Assert.Equal(["sc", "gift"], right.Pinned.Select(line => line.Id));
        Assert.Equal(["gift", "sc"], right.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        Assert.Same(right.Pinned[0], right.Feed.Items[1]);
        Assert.Same(right.Pinned[1], right.Feed.Items[0]);
        Assert.Equal(2, view.Tabs.All.Unread);
        view.ToggleUnreadFilter();
        view.MarkCurrentRead();
        Layout(view);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.Equal(2, right.Pinned.Count);
        Assert.Empty(right.Feed.Items);
        Assert.All(right.Pinned, line => Assert.True(line.IsMarkedRead));
        settings.SwitchPreset("观众");
        view.Configure(settings, false);
        Layout(view);
        Assert.All(view.Workspace.Panes, pane => Assert.Empty(pane.Pinned));
        Assert.Equal(["gift", "sc"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        for (int i = 0; i < 550; i++)
        {
            timeline.Accept(Message(MessageKind.Chat, $"c-{i}"));
        }

        Layout(view);
        settings.SwitchPreset("主播");
        view.Configure(settings, false);
        Layout(view);
        right = view.Workspace.For(FeedGroup.Gift);
        Assert.Equal(["sc", "gift"], right.Pinned.Select(line => line.Id));
        timeline.Accept(Message(MessageKind.SuperChatDelete, "sc"));
        Layout(view);
        Assert.Equal(["sc", "gift"], right.Pinned.Select(line => line.Id));
        Assert.All(right.Pinned, line => Assert.True(line.IsMarkedRead));
        Assert.Empty(right.Feed.Items);
        Assert.Equal(0, view.Tabs[FeedGroup.SuperChat].Unread);
        view.ToggleUnreadFilter();
        Layout(view);
        Assert.Equal(3, right.Feed.Items.Count);
        ChatLine notice = Assert.Single(right.Feed.Items.Cast<ChatLine>(), line => !line.IsPinned);
        Assert.Equal(LiveEventKind.SuperChatRecall, notice.Event);
        Assert.Contains("晚上好", notice.Text);
        Assert.False(notice.CanMarkRead);
        Assert.Equal(0, view.Tabs[FeedGroup.Interaction].Unread);
        Assert.Equal(0, view.Tabs[FeedGroup.SuperChat].Unread);
        view.Attach(102, new MessageTimeline());
        Layout(view);
        Assert.All(view.Workspace.Panes, pane => Assert.Empty(pane.Pinned));
    });

    [Fact]
    public Task EachModeRestoresItsOwnSettingsWithoutLosingTheDraftOrSharedAppearance() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { ShowTime = true, MaintainPresence = false, FontSize = 17 };
        ToolbarItem[] viewerButtons = settings.Toolbar = Enumerable.Reverse(settings.Toolbar).ToArray();
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        ChatView view = Open(settings, new());
        ChatViewModel model = Assert.IsType<ChatViewModel>(view.DataContext);
        Assert.True(model.ShowTime);
        Assert.Equal(17, model.TextSize);
        view.Composer.Input.Text = "稍后发送";
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.False(view.Workspace.IsSplit);
        SettingsView options = new();
        options.Open(settings, null, true);
        options.Changed += () => view.Configure(settings, compact: false);
        options.SplitColumns.IsChecked = true;
        options.SplitColumns.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Layout(view);
        Assert.True(view.Workspace.IsSplit);
        WorkspaceLayout layout = WorkspaceLayout.Create(settings.ChatLayout, 2)
            .Dock(FeedGroup.Gift, FeedGroup.Chat, DockPosition.Center);
        view.Workspace.Edit(layout);
        view.ToggleComposer();
        Assert.False(settings.ShowComposer);
        Assert.Equal(Visibility.Collapsed, view.Composer.Visibility);
        view.ToggleUnreadFilter();
        Assert.True(settings.OnlyUnread);
        Assert.Equal("观众", settings.CurrentPreset);

        settings.SwitchPreset("主播");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.NotSame(view.Workspace.For(FeedGroup.Chat), view.Workspace.For(FeedGroup.Gift));
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.Equal("稍后发送", view.Draft);
        Assert.False(settings.OnlyUnread);
        Assert.False(model.ShowTime);
        Assert.Equal(17, model.TextSize);
        Assert.False(settings.MaintainPresence);
        Assert.Equal(settings.DefaultToolbar, settings.Toolbar);
        settings.MaintainPresence = true;
        settings.ShowGiftPrice = false;
        settings.KeepImportantUnread = true;
        options.Open(settings, null, true);
        options.SingleColumn.IsChecked = true;
        options.SingleColumn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        view.ToggleComposer();
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.False(settings.ShowComposer);
        Assert.Equal(Visibility.Collapsed, view.Composer.Visibility);

        settings.SwitchPreset("观众");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Same(view.Workspace.For(FeedGroup.Chat), view.Workspace.For(FeedGroup.Gift));
        Assert.NotSame(view.Workspace.For(FeedGroup.Chat), view.Workspace.For(FeedGroup.SuperChat));
        Assert.Equal("暂无未读", view.EmptyHint.Text);
        Assert.Equal(Visibility.Collapsed, view.Composer.Visibility);
        Assert.True(settings.OnlyUnread);
        Assert.False(settings.MaintainPresence);
        Assert.False(settings.KeepImportantUnread);
        Assert.True(model.ShowTime);
        Assert.True(model.ShowGiftPrice);
        Assert.Equal(viewerButtons, settings.Toolbar);
        settings.ResetPreset();
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.False(view.Workspace.IsSplit);
        Assert.Null(settings.ChatLayout.Workspace);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.False(settings.OnlyUnread);
        Assert.True(settings.MaintainPresence);
        Assert.False(model.ShowTime);
        Assert.Equal(settings.DefaultToolbar, settings.Toolbar);
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Gift));

        settings.SwitchPreset("主播");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.False(view.Workspace.IsSplit);
        Assert.Equal(Visibility.Collapsed, view.Composer.Visibility);
        Assert.True(settings.MaintainPresence);
        Assert.True(settings.KeepImportantUnread);
        Assert.False(model.ShowGiftPrice);
        settings.ResetPreset();
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.NotSame(view.Workspace.For(FeedGroup.Chat), view.Workspace.For(FeedGroup.Gift));
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.False(settings.OnlyUnread);
        Assert.False(settings.MaintainPresence);
        Assert.False(settings.KeepImportantUnread);
        Assert.True(model.ShowGiftPrice);
        Assert.Equal(17, model.TextSize);
        Assert.Equal("稍后发送", view.Draft);
    });

    [Fact]
    public Task InputOnlyTemporarilyShowsTheComposerAndComposeSavesItsVisibility() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        ChatView view = Open(settings, new());
        view.Composer.Input.Text = "稍后发送";
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        view.ToggleComposer();
        Assert.Equal(Visibility.Collapsed, view.Composer.Visibility);
        Assert.False(settings.ShowComposer);
        view.Configure(settings, compact: false, inputOnly: true);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.False(settings.ShowComposer);
        view.Configure(settings, compact: true);
        Assert.Equal(Visibility.Visible, view.ExpandComposer.Visibility);
        view.Compose();
        Assert.True(settings.ShowComposer);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.Equal("稍后发送", view.Draft);
        Assert.Equal("主播", settings.CurrentPreset);
    });

    [Fact]
    public Task SilentViewerSuspendsTheUnreadFilterAndSwitchingBackRestoresIt() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Chat, "chat"));
        timeline.Accept(Message(MessageKind.Gift, "gift"));
        Layout(view);
        Assert.True(view.CanFilterUnread);
        view.ToggleUnreadFilter();
        Assert.True(settings.OnlyUnread);
        Assert.Empty(view.Feed.Items);

        settings.SwitchPreset("观众");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.False(view.CanFilterUnread);
        Assert.Equal("等待新消息", view.EmptyHint.Text);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.Equal(["chat", "gift"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        view.OnlyUnreadChanged += _ => Assert.Fail("静默模式中不可修改筛选");
        view.ToggleUnreadFilter();
        Assert.False(settings.OnlyUnread);

        settings.SwitchPreset("主播");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.True(view.CanFilterUnread);
        Assert.True(settings.OnlyUnread);
        Assert.True(view.OnlyUnread);
        Assert.Empty(view.Feed.Items);
        Assert.Equal("gift", Assert.Single(view.Workspace.For(FeedGroup.Gift).Feed.Items.Cast<ChatLine>()).Id);
        Assert.Equal(1, view.Tabs.All.Unread);
    });

    [Fact]
    public Task CompactFilterTracksTheLastEnabledNonSilentEvent() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { OnlyUnread = true };
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.OnDisplay);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Chat, "chat"));
        view.Configure(settings, compact: true);
        Layout(view, 336);
        Assert.Equal(Visibility.Visible, view.ClearUnreadFilter.Visibility);
        Assert.Empty(view.Feed.Items);
        settings.SetEventVisible(LiveEventKind.Gift, false);
        view.Configure(settings, compact: true);
        Layout(view, 336);
        Assert.Equal(Visibility.Collapsed, view.ClearUnreadFilter.Visibility);
        Assert.Equal("chat", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        view.ClearUnreadFilter.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(settings.OnlyUnread);
        settings.SetEventVisible(LiveEventKind.Gift, true);
        view.Configure(settings, compact: true);
        Layout(view, 336);
        Assert.Equal(Visibility.Visible, view.ClearUnreadFilter.Visibility);
        Assert.Empty(view.Feed.Items);
        Click(view.ClearUnreadFilter);
        Assert.False(settings.OnlyUnread);
        Assert.Equal("chat", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
    });

    [Fact]
    public Task UnreadFilterFollowRulesAndStatisticsBelongToTheSelectedMode() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        Assert.False(settings.IsEventVisible(LiveEventKind.Follow));
        settings.SetEventVisible(LiveEventKind.Follow, true);
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Manual);
        settings.SetEventVisible(LiveEventKind.LikeCount, true);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Chat, "seen"));
        timeline.Accept(Message(MessageKind.Interaction, "follow", LiveEventKind.Follow));
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "42", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.LikeCount });
        Layout(view);
        view.ToggleUnreadFilter();
        Assert.True(settings.OnlyUnread);
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.Equal("follow", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        Assert.Equal("点赞数 42", view.StatisticsText.Text);
        settings.SwitchPreset("主播");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.True(view.Workspace.IsSplit);
        Assert.False(settings.OnlyUnread);
        Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(LiveEventKind.Follow));
        Assert.Equal("seen", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        Assert.Equal("follow", Assert.Single(view.Workspace.For(FeedGroup.Interaction).Feed.Items.Cast<ChatLine>()).Id);
        Assert.Equal(0, view.Tabs[FeedGroup.Interaction].Unread);
        Assert.Equal("点赞数 42", view.StatisticsText.Text);
        settings.SetEventVisible(LiveEventKind.LikeCount, false);
        settings.SetEventVisible(LiveEventKind.Follow, false);
        view.Configure(settings, compact: false);
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "65", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.Watched });
        Layout(view);
        Assert.Equal("看过 65", view.StatisticsText.Text);
        Assert.Empty(view.Workspace.For(FeedGroup.Interaction).Feed.Items);
        settings.SwitchPreset("观众");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.True(settings.OnlyUnread);
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Follow));
        Assert.Equal("follow", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        Assert.Equal(1, view.Tabs.All.Unread);
        Assert.Equal("点赞数 42", view.StatisticsText.Text);
        view.ToggleUnreadFilter();
        Assert.Equal(["seen", "follow"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        settings.ResetPreset();
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.False(settings.IsEventVisible(LiveEventKind.Follow));
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Follow));
        Assert.Equal(Visibility.Collapsed, view.StatisticsBar.Visibility);
        Assert.Equal("seen", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        settings.SwitchPreset("主播");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.False(settings.IsEventVisible(LiveEventKind.Follow));
        Assert.Equal("看过 65", view.StatisticsText.Text);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task BurstBeforeFirstRefreshPreservesImportantUnreadAcrossModesAndSuperChatRecall(bool showRecall) =>
        host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.KeepImportantUnread = true;
        settings.SetEventVisible(LiveEventKind.SuperChatRecall, showRecall);
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Manual);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Assert.True(view.Workspace.IsSplit);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        timeline.Accept(Message(MessageKind.Gift, "flower"));
        timeline.Accept(Message(MessageKind.SuperChat, "sc"));
        timeline.Accept(Message(MessageKind.Interaction, "guard", LiveEventKind.Guard));
        timeline.Accept(Message(MessageKind.Interaction, "follow", LiveEventKind.Follow));
        for (int i = 0; i < 650; i++)
        {
            timeline.Accept(Message(MessageKind.Chat, $"c-{i}"));
        }

        Layout(view);
        Assert.Equal(500, view.Feed.Items.Count);
        PaneSurface surface = Descendants<PaneSurface>(view).Single(item => item.Groups.HasFlag(FeedGroup.Gift));
        Assert.Equal("待处理 3", surface.Pending.Text);
        Assert.Equal(FontWeights.SemiBold, surface.Pending.FontWeight);
        Assert.Equal(3, view.Tabs.All.Unread);
        Assert.Equal(1, view.Tabs[FeedGroup.Guard].Unread);
        Assert.Equal(0, view.Tabs[FeedGroup.Interaction].Unread);

        settings.SwitchPreset("观众");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.False(view.Workspace.IsSplit);
        Assert.False(settings.KeepImportantUnread);
        Assert.Equal(500, view.Feed.Items.Count);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.All(view.Feed.Items.Cast<ChatLine>(), line => Assert.Equal(MessageKind.Chat, line.Kind));
        settings.SwitchPreset("主播");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Equal(3, view.Tabs.All.Unread);
        ListBox support = view.Workspace.For(FeedGroup.Gift).Feed;
        Assert.Equal(["flower", "sc", "guard"], support.Items.Cast<ChatLine>().Select(line => line.Id));
        timeline.Accept(Message(MessageKind.SuperChatDelete, "sc"));
        Layout(view);
        Assert.Equal(3, view.Tabs.All.Unread);
        Assert.Equal(1, view.Tabs[FeedGroup.SuperChat].Unread);
        Assert.Equal("sc", Assert.Single(support.Items.Cast<ChatLine>(), line =>
            line.Kind == MessageKind.SuperChat).Id);
        surface = Descendants<PaneSurface>(view).Single(item => item.Groups.HasFlag(FeedGroup.Gift));
        Assert.Equal("待处理 3", surface.Pending.Text);
        Assert.Equal(FontWeights.SemiBold, surface.Pending.FontWeight);
        Click(surface.MarkPaneRead);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.Equal(Visibility.Collapsed, surface.Pending.Visibility);
        if (showRecall)
        {
            Assert.Equal(LiveEventKind.SuperChatRecall, Assert.Single(support.Items.Cast<ChatLine>()).Event);
        }
        else
        {
            Assert.Empty(support.Items);
        }

        Assert.Equal(500, timeline.Read().Length);
    });

    [Fact]
    public Task ExplicitReadPersistsWhenAGuardPurchaseIsCorrectedToAnAutoReadRenewal() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.KeepImportantUnread = true;
        settings.OnlyUnread = true;
        settings.SetReadMode(LiveEventKind.GuardRenew, ReadMode.OnDisplay);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Interaction, "order", LiveEventKind.Guard));
        Layout(view);
        view.MarkCurrentRead();
        timeline.Accept(Message(MessageKind.Interaction, "order", LiveEventKind.GuardRenew));
        Layout(view);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.Empty(view.Workspace.For(FeedGroup.Guard).Feed.Items);
        Assert.True(Assert.Single(timeline.Read()).IsMarkedRead);
    });

    [Fact]
    public Task FilterDuringPauseRemovesExpiredRowsAndExplicitReadSurvivesSwitching() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { OnlyUnread = true };
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        MessageTimeline timeline = new(1);
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Chat, "first"));
        Layout(view);
        view.TogglePause();
        timeline.Accept(Message(MessageKind.Gift, "flower"));
        Layout(view);
        Assert.Empty(view.Feed.Items);
        Assert.Equal(1, view.Tabs.All.Unread);
        view.MarkCurrentRead();
        Assert.Empty(view.Feed.Items);
        Assert.Equal(0, view.Tabs.All.Unread);
        settings.SwitchPreset("主播");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.False(settings.OnlyUnread);
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Gift));
        Assert.True(Assert.Single(view.Workspace.For(FeedGroup.Gift).Feed.Items.Cast<ChatLine>()).IsMarkedRead);
        view.ToggleUnreadFilter();
        Assert.Empty(view.Workspace.For(FeedGroup.Gift).Feed.Items);
        settings.SwitchPreset("观众");
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.True(settings.OnlyUnread);
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Gift));
        Assert.Empty(view.Workspace.For(FeedGroup.Gift).Feed.Items);
        view.ToggleUnreadFilter();
        Layout(view);
        Assert.True(Assert.Single(view.Workspace.For(FeedGroup.Gift).Feed.Items.Cast<ChatLine>()).IsMarkedRead);
        Assert.Equal(0, view.Tabs.All.Unread);
    });

    [Fact]
    public Task NewDisplayRowsStayHiddenWithoutBeingReadByTheFilter() => host.RunAsync(() =>
    {
        AppSettings settings = new() { OnlyUnread = true };
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.OnDisplay);
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Silent);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Chat, "chat"));
        timeline.Accept(Message(MessageKind.Gift, "gift"));
        timeline.Accept(Message(MessageKind.SuperChat, "silent"));
        Layout(view);
        Assert.Equal("gift", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        Assert.Single(Descendants<Button>(view.Feed), button => button.Name == "MarkRead");
        Assert.Equal(1, view.Tabs.All.Unread);
        Assert.Equal(0, view.Tabs[FeedGroup.Chat].Unread);

        view.MarkAllRead();
        Layout(view);
        Assert.Empty(view.Feed.Items);
        Assert.False(view.CanMarkCurrentRead);
        Assert.Equal(["gift"], timeline.Read().Where(item => item.IsMarkedRead).Select(item => item.Message.Id));
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        view.ToggleUnreadFilter();
        Layout(view);
        Assert.Equal(1, view.Tabs[FeedGroup.Chat].Unread);
        view.Tabs.SelectAll();
        Layout(view);
        Assert.Equal(3, view.Feed.Items.Count);
        Assert.Equal(0, view.Tabs.All.Unread);
        Assert.Equal([false, true, false], view.Feed.Items.Cast<ChatLine>().Select(line => line.CanMarkRead));
    });

    [Fact]
    public Task FilterOnlyCountsAndMarksManualRowsInSplitPanes() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.KeepImportantUnread = true;
        settings.SetEventVisible(LiveEventKind.Like, true);
        settings.SetReadMode(LiveEventKind.Like, ReadMode.Silent);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Chat, "seen"));
        timeline.Accept(Message(MessageKind.Gift, "gift"));
        timeline.Accept(Message(MessageKind.Interaction, "like", LiveEventKind.Like));
        Layout(view);
        view.ToggleUnreadFilter();
        timeline.Accept(Message(MessageKind.Chat, "new"));
        Layout(view);
        Assert.Equal(1, view.Tabs.All.Unread);
        Assert.Empty(view.Feed.Items);
        Assert.Equal(0, view.Workspace.For(FeedGroup.Chat).UnreadCount);
        ListBox gifts = view.Workspace.For(FeedGroup.Gift).Feed;
        Assert.Equal("gift", Assert.Single(gifts.Items.Cast<ChatLine>()).Id);
        Click(Descendants<Button>(gifts).Single(button => button.Name == "MarkRead"));
        Assert.Empty(gifts.Items);
        Assert.Equal(0, view.Tabs.All.Unread);
        view.TogglePause();
        view.MarkCurrentRead();
        Assert.Empty(view.Feed.Items);
        Assert.Equal(0, view.Tabs.All.Unread);
        view.ToggleUnreadFilter();
        Layout(view);
        Assert.Equal(2, view.Feed.Items.Count);
        Assert.Equal(2, gifts.Items.Count);
        Assert.All(view.Feed.Items.Cast<ChatLine>(), line => Assert.False(line.CanMarkRead || line.IsMarkedRead));
        Assert.True(gifts.Items.Cast<ChatLine>().Single(line => line.Id == "gift").IsMarkedRead);
        Click(Descendants<Button>(gifts).Single(button => button.Name == "MarkRead"));
        Assert.Equal(1, view.Tabs[FeedGroup.Gift].Unread);
        Layout(view, 336);
        Assert.False(view.Workspace.IsSplit);
        Assert.Equal(1, view.Tabs.All.Unread);
        Assert.Equal(4, view.Feed.Items.Count);
    });
}
