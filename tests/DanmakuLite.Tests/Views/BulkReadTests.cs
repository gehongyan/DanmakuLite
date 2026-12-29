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
public sealed class BulkReadTests(WpfTestHost host)
{
    private static ChatView Open(AppSettings settings, MessageTimeline timeline)
    {
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        return view;
    }

    private static void Layout(ChatView view, int width = 336)
    {
        view.Refresh();
        view.Measure(new Size(width, 504));
        view.Arrange(new Rect(0, 0, width, 504));
        view.UpdateLayout();
    }

    private static void Click(Button button)
    {
        Assert.Equal(Visibility.Visible, button.Visibility);
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static LiveMessage Message(MessageKind kind, LiveEventKind? activity = null, string? id = null) =>
        new(kind, "小夏", "你好", DateTimeOffset.UnixEpoch, id) { Event = activity };

    private static IEnumerable<T> Children<T>(DependencyObject parent) where T : FrameworkElement
    {
        if (parent is T item)
        {
            yield return item;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            foreach (T child in Children<T>(VisualTreeHelper.GetChild(parent, i)))
            {
                yield return child;
            }
        }
    }

    private static IEnumerable<Button> ReadButtons(ChatView view) =>
        Children<Button>(view.Feed).Where(button => button.Name == "MarkRead");

    private static void Counts(ChatView view, int chat = 0, int gift = 0, int sc = 0, int guard = 0,
        int entrance = 0, int interaction = 0, int activity = 0, int room = 0)
    {
        Assert.Equal(chat, view.Tabs[FeedGroup.Chat].Unread);
        Assert.Equal(gift, view.Tabs[FeedGroup.Gift].Unread);
        Assert.Equal(sc, view.Tabs[FeedGroup.SuperChat].Unread);
        Assert.Equal(guard, view.Tabs[FeedGroup.Guard].Unread);
        Assert.Equal(entrance, view.Tabs[FeedGroup.Entrance].Unread);
        Assert.Equal(interaction, view.Tabs[FeedGroup.Interaction].Unread);
        Assert.Equal(activity, view.Tabs[FeedGroup.Activity].Unread);
        Assert.Equal(room, view.Tabs[FeedGroup.Room].Unread);
        Assert.Equal(chat + gift + sc + guard + entrance + interaction + activity + room, view.Tabs.All.Unread);
    }

    [Fact]
    public Task EveryFeedEventCanIndependentlyRequireManualReading() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        LiveEventKind[] kinds = Enum.GetValues<LiveEventKind>().Where(k =>
            LiveEventOptions.Feed(k) != FeedGroup.None).ToArray();
        foreach (LiveEventKind kind in kinds)
        {
            settings.SetEventVisible(kind, true);
            settings.SetReadMode(kind, ReadMode.Manual);
        }
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        foreach (LiveEventKind kind in kinds)
        {
            LiveMessage message = kind switch
            {
                LiveEventKind.Chat => Message(MessageKind.Chat),
                LiveEventKind.Mirror or LiveEventKind.GuardChat or LiveEventKind.EmoticonChat
                    or LiveEventKind.GuardEmoticonChat => Message(MessageKind.Chat, kind),
                LiveEventKind.Gift => Message(MessageKind.Gift),
                LiveEventKind.SuperChat => Message(MessageKind.SuperChat),
                _ => Message(MessageKind.Interaction, kind)
            };
            timeline.Accept(message);
        }
        Layout(view);
        Assert.Equal(kinds.Length, view.Feed.Items.Count);
        Counts(view, chat: 6, gift: 1, sc: 2, guard: 2, entrance: 3, interaction: 4, activity: 8, room: 10);
        Assert.True(view.HasReadAction);
        Assert.True(view.CanMarkCurrentRead);
        Assert.All(view.Feed.Items.Cast<ChatLine>(), row => Assert.True(row.CanMarkRead));
        view.MarkCurrentRead();
        Counts(view);
        Assert.All(view.Feed.Items.Cast<ChatLine>(), row => Assert.True(row.IsMarkedRead));
        Assert.False(view.CanMarkCurrentRead);
    });

    [Theory]
    [InlineData(LiveEventKind.Enter, LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.EntryEffect, LiveEventKind.Enter)]
    [InlineData(LiveEventKind.GuardEntry, LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.Enter, LiveEventKind.GuardEntry)]
    public Task PreviewAndManualArrivalsCanCoexist(LiveEventKind preview, LiveEventKind manual) => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(preview, true);
        settings.SetEventVisible(manual, true);
        settings.SetReadMode(manual, ReadMode.Manual);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Interaction, preview) with { Nickname = "小雪" });
        timeline.Accept(Message(MessageKind.Interaction, manual) with { Nickname = "小春" });
        Layout(view);
        Assert.Equal("小雪", view.EntryName.Text);
        Assert.Equal("小春", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Nickname);
        Counts(view, entrance: 1);
        Click(Assert.Single(ReadButtons(view)));
        Counts(view);
        view.Tabs[FeedGroup.Entrance].IsChecked = true;
        Layout(view);
        Assert.Equal(2, view.Feed.Items.Count);
        Assert.NotNull(Assert.Single(ReadButtons(view)).ContentTemplate);
    });

    [Fact]
    public Task ReadingAnActivityLeavesRoomEventsAndBothSuperChatRowsPending() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        foreach (LiveEventKind kind in new[] { LiveEventKind.LotteryAward, LiveEventKind.AdminAdd,
                     LiveEventKind.SuperChat, LiveEventKind.SuperChatRecall })
        {
            settings.SetEventVisible(kind, true);
            settings.SetReadMode(kind, ReadMode.Manual);
        }
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.LotteryAward));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.AdminAdd));
        timeline.Accept(Message(MessageKind.SuperChat, id: "sc"));
        timeline.Accept(Message(MessageKind.SuperChatDelete, id: "sc"));
        Layout(view);
        Counts(view, activity: 1, room: 1, sc: 2);
        view.Tabs[FeedGroup.Activity].IsChecked = true;
        Assert.Equal(LiveEventKind.LotteryAward, Assert.Single(view.Feed.Items.Cast<ChatLine>()).Event);
        view.MarkCurrentRead();
        Counts(view, room: 1, sc: 2);
        Assert.True(view.HasReadAction);
        Assert.False(view.CanMarkCurrentRead);
        view.Tabs[FeedGroup.SuperChat].IsChecked = true;
        Assert.Equal(2, view.Feed.Items.Count);
        Assert.Equal(LiveEventKind.SuperChatRecall, view.Feed.Items.Cast<ChatLine>().Last().Event);
        view.MarkCurrentRead();
        Counts(view, room: 1);
        view.Tabs[FeedGroup.Room].IsChecked = true;
        Assert.Equal(LiveEventKind.AdminAdd, Assert.Single(view.Feed.Items.Cast<ChatLine>()).Event);
        view.MarkCurrentRead();
        Counts(view);
    });

    [Fact]
    public Task ReadingOneTabKeepsOtherCategoriesPendingAndRowsCanBeReopenedFromAll() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        settings.SetEventVisible(LiveEventKind.Follow, true);
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.Silent);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        timeline.Accept(Message(MessageKind.Gift, id: "first"));
        timeline.Accept(Message(MessageKind.Chat));
        timeline.Accept(Message(MessageKind.SuperChat, id: "sc"));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Follow));
        timeline.Accept(Message(MessageKind.Gift, id: "second"));
        Layout(view);
        Counts(view, gift: 2, sc: 1, interaction: 1);
        view.MarkCurrentRead();
        Counts(view, sc: 1, interaction: 1);
        Assert.All(view.Feed.Items.Cast<ChatLine>(), line => Assert.True(line.IsMarkedRead));

        view.Tabs.All.IsChecked = true;
        Layout(view);
        Counts(view, sc: 1, interaction: 1);
        Button undo = Assert.Single(ReadButtons(view), button => button.DataContext is ChatLine { Id: "first" });
        Assert.Equal(Visibility.Hidden, undo.Visibility);
        undo.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Counts(view, gift: 1, sc: 1, interaction: 1);
        timeline.Accept(Message(MessageKind.SuperChatDelete, id: "sc"));
        Layout(view);
        Counts(view, gift: 1, sc: 1, interaction: 1);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Layout(view);
        Assert.Equal([false, true], view.Feed.Items.Cast<ChatLine>().Select(line => line.IsMarkedRead));
    });

    [Fact]
    public Task PausedTabIncludesPendingArrivalsUpToTheClickWithoutResumingScroll() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.OnDisplay);
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.OnDisplay);
        ChatView view = Open(settings, timeline);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        Layout(view);
        view.TogglePause();
        timeline.Accept(Message(MessageKind.Chat));
        timeline.Accept(Message(MessageKind.Gift));
        Layout(view);
        Counts(view, chat: 1, gift: 1);
        // 这条消息在计时器的两次刷新之间到达，点击时已在时间线里。
        timeline.Accept(Message(MessageKind.Chat));
        view.MarkCurrentRead();
        Counts(view, gift: 1);
        timeline.Accept(Message(MessageKind.Chat));
        Layout(view);
        Counts(view, chat: 1, gift: 1);
        Assert.True(Assert.Single(view.Workspace.Panes).Paused);
        Assert.Empty(view.Feed.Items);
        Click(view.Jump);
        Assert.Equal(3, view.Feed.Items.Count);
        Counts(view, gift: 1);
    });

    [Fact]
    public Task AllIncludesOlderEntrancesEvenWhenThePreviewOnlyShowsTheLatest() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetReadMode(LiveEventKind.Enter, ReadMode.OnDisplay);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Enter));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Enter) with { Nickname = "小秋" });
        Layout(view);
        Assert.Empty(view.Feed.Items);
        Assert.Equal("小秋", view.EntryName.Text);
        Counts(view, entrance: 1);
        view.MarkCurrentRead();
        Counts(view);
        view.Tabs[FeedGroup.Entrance].IsChecked = true;
        Layout(view);
        Assert.Equal(2, view.Feed.Items.Count);
        Counts(view);
    });

    [Fact]
    public Task ReadingAllDoesNotTouchHiddenEventsOrRoomStatistics() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        settings.SetEventVisible(LiveEventKind.Gift, false);
        settings.SetEventVisible(LiveEventKind.LikeCount, true);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        timeline.Accept(Message(MessageKind.Gift));
        timeline.Accept(Message(MessageKind.SuperChat));
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "0", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.LikeCount });
        Layout(view);
        Counts(view, sc: 1);
        long revision = timeline.StatisticsRevision;
        view.MarkCurrentRead();
        Counts(view);
        Assert.Equal(revision, timeline.StatisticsRevision);
        Assert.Equal("0", timeline.ReadStatistics()[LiveEventKind.LikeCount]);
        settings.SetEventVisible(LiveEventKind.Gift, true);
        view.Configure(settings, compact: false);
        Layout(view);
        Counts(view, gift: 1);
    });

    [Fact]
    public Task MixedModesWithinInteractionTabCanReturnToTheSilentPreset() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Like, true);
        settings.SetEventVisible(LiveEventKind.Follow, true);
        settings.SetReadMode(LiveEventKind.Like, ReadMode.OnDisplay);
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Manual);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Guard));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Like));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Follow));
        Layout(view);
        Counts(view, interaction: 2);
        view.Tabs[FeedGroup.Interaction].IsChecked = true;
        Layout(view);
        Counts(view, interaction: 1);
        Assert.Equal(
        [
            LiveEventKind.Like,
            LiveEventKind.Follow
        ], view.Feed.Items.Cast<ChatLine>().Select(line => Assert.NotNull(line.Event)));
        Assert.True(Assert.Single(ReadButtons(view)).DataContext is ChatLine { Event: LiveEventKind.Follow });
        settings.SetReadMode(LiveEventKind.Follow, null);
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Empty(ReadButtons(view));
        Counts(view);
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Follow));
        Layout(view);
        Counts(view);
    });

    [Fact]
    public Task AGroupedPaneMarksItsOwnKindsEvenWhenInteractionEventsSpanTwoPanes() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.ChatLayout = new() { Columns = 3 };
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Manual);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Layout(view, 920);
        timeline.Accept(Message(MessageKind.Chat));
        timeline.Accept(Message(MessageKind.Gift));
        timeline.Accept(Message(MessageKind.SuperChat));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Guard));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Follow));
        Layout(view, 920);
        Counts(view, chat: 1, gift: 1, sc: 1, guard: 1, interaction: 1);
        PaneSurface surface = Assert.Single(Children<PaneSurface>(view), pane => pane.Groups.HasFlag(FeedGroup.Gift));
        Assert.Equal(FeedGroup.Gift | FeedGroup.SuperChat | FeedGroup.Guard, surface.Groups);
        view.TogglePause();
        timeline.Accept(Message(MessageKind.Gift));
        Layout(view, 920);
        Click(surface.MarkPaneRead);
        Counts(view, chat: 1, interaction: 1);
        Assert.All(view.Workspace.Panes, pane => Assert.True(pane.Paused));
        timeline.Accept(Message(MessageKind.Gift));
        Layout(view, 920);
        Counts(view, chat: 1, gift: 1, interaction: 1);
        view.MarkCurrentRead();
        Counts(view);
        Assert.All(view.Workspace.Panes, pane => Assert.True(pane.Paused));
        Click(view.Jump);
        Assert.Equal(7, view.Workspace.Panes.Sum(pane => pane.Feed.Items.Count));
        Counts(view);
    });

    [Fact]
    public Task FloatingPaneMarksOnlyItsEventsWhileAllIncludesTheFloatingPane() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { ChatLayout = new() };
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        MessageTimeline timeline = new();
        ChatView view = Open(settings, timeline);
        Window owner = new()
        { ShowInTaskbar = false, ShowActivated = false, Content = view };
        try
        {
            Layout(view, 720);
            WorkspaceLayout layout = WorkspaceLayout.Create(settings.ChatLayout, 2);
            view.Workspace.Edit(layout.Float(FeedGroup.Gift, 20, 20));
            FloatingFeedWindow floating = Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>());
            FrameworkElement content = Assert.IsType<FrameworkElement>(floating.Content, exactMatch: false);
            content.Measure(new Size(320, 400));
            content.Arrange(new Rect(0, 0, 320, 400));
            content.UpdateLayout();
            PaneSurface surface = Assert.Single(Children<PaneSurface>(content));
            Assert.True(surface.Floating);
            Assert.Equal(FeedGroup.Gift, surface.Groups);
            timeline.Accept(Message(MessageKind.Gift));
            timeline.Accept(Message(MessageKind.SuperChat));
            Layout(view, 720);
            Counts(view, gift: 1, sc: 1);
            Click(surface.MarkPaneRead);
            Counts(view, sc: 1);
            timeline.Accept(Message(MessageKind.Gift));
            Layout(view, 720);
            Counts(view, gift: 1, sc: 1);
            view.MarkCurrentRead();
            Counts(view);
            ChatLine[] gifts = view.Workspace.For(FeedGroup.Gift).Feed.Items.Cast<ChatLine>().ToArray();
            Assert.Equal(2, gifts.Length);
            Assert.All(gifts, item => Assert.True(item.IsMarkedRead));
        }
        finally
        {
            view.Workspace.CloseWindows();
            owner.Close();
        }
    });
}
