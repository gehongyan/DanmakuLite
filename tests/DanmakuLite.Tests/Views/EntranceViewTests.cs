using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Persistence;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class EntranceViewTests(WpfTestHost host)
{
    private static ChatView CreateView(MessageTimeline timeline, AppSettings settings)
    {
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        Layout(view);
        return view;
    }

    private static void Layout(ChatView view, int width = 336)
    {
        view.Measure(new Size(width, 388));
        view.Arrange(new Rect(0, 0, width, 388));
        view.UpdateLayout();
    }

    private static void SelectEntrances(ChatView view)
    {
        view.Tabs[FeedGroup.Entrance].IsChecked = true;
        Layout(view);
    }

    private static LiveMessage Entrance(string name, LiveEventKind kind = LiveEventKind.Enter, int second = 0) =>
        new(MessageKind.Interaction, name, "进入了直播间", DateTimeOffset.UnixEpoch.AddSeconds(second)) { Event = kind };

    private static IEnumerable<T> Elements<T>(DependencyObject root) where T : FrameworkElement
    {
        if (root is T element)
        {
            yield return element;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (T child in Elements<T>(VisualTreeHelper.GetChild(root, i)))
            {
                yield return child;
            }
        }
    }

    private static IEnumerable<T> Badges<T>(MessageText message) where T : FrameworkElement =>
        message.Inlines.OfType<InlineUIContainer>().Select(inline => inline.Child).OfType<T>();

    private static IEnumerable<string> Labels(MessageText message) =>
        Badges<FrameworkElement>(message)
            .Where(badge => badge is MessageBadge or WealthBadge)
            .Select(AutomationProperties.GetName);

    [Fact]
    public Task ObsoleteRankFilterCannotHideAdmiralsOrGovernorsInAnyRoom() => host.RunAsync(() =>
    {
        AppSettings settings = SettingsReader.Read(
            """{"CaptainEntriesOnly":true,"EventVisibility":{"GuardEntry":true}}"""u8, 1920, 1080);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        timeline.Accept(Entrance("甲", LiveEventKind.GuardEntry) with { GuardLevel = 2 });
        timeline.Accept(Entrance("乙", LiveEventKind.GuardEntry) with { GuardLevel = 3 });
        SelectEntrances(view);
        Assert.Equal(["甲", "乙"], view.Feed.Items.Cast<ChatLine>().Select(row => row.Nickname));
        MessageTimeline next = new();
        view.Attach(102, next);
        next.Accept(Entrance("甲", LiveEventKind.GuardEntry) with { GuardLevel = 1 });
        next.Accept(Entrance("乙", LiveEventKind.GuardEntry) with { GuardLevel = 3 });
        Assert.Equal(["甲", "乙"], next.Read().Select(row => row.Message.Nickname));
    });

    [Fact]
    public Task GuardEntryUsesTheEntrancePreviewAndGuardChatHasItsOwnChatSwitch() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        foreach (LiveEventKind kind in Enum.GetValues<LiveEventKind>())
        {
            settings.SetEventVisible(kind, kind is LiveEventKind.GuardChat or LiveEventKind.RoomChange);
        }

        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "", "分区变化", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.RoomChange });
        timeline.Accept(new LiveMessage(MessageKind.Chat, "甲", "普通弹幕", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.Chat, "乙", "晚上好", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.GuardChat });
        view.Refresh();
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Chat].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Entrance].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Interaction].Visibility);
        Assert.Equal("晚上好", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Text);
        settings.SetEventVisible(LiveEventKind.GuardEntry, true);
        view.Configure(settings, compact: false);
        timeline.Accept(Entrance("乙", LiveEventKind.GuardEntry));
        view.Refresh();
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Entrance].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Interaction].Visibility);
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        Assert.Equal("乙", view.EntryName.Text);
        Assert.Equal("大航海进场", view.EntryAction.Text);
        Assert.Equal("晚上好", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Text);
        SelectEntrances(view);
        ChatLine arrival = Assert.Single(view.Feed.Items.Cast<ChatLine>());
        Assert.True(arrival.IsEntrance);
        Assert.Equal(FeedGroup.Entrance, arrival.Group);
        Assert.Equal("大航海进场", arrival.EventLabel);
        settings.SetEventVisible(LiveEventKind.GuardEntry, false);
        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Entrance].Visibility);
        Assert.True(view.Tabs.All.IsChecked);
    });

    [Fact]
    public Task ManualGuardEntranceWrapsTheWholeNameBetweenBadgesAndReadActions() => host.RunAsync(() =>
    {
        AppSettings settings = new() { ShowMessagePins = true, ShowWealthLevel = true, FontSize = 15 };
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetEventVisible(LiveEventKind.GuardEntry, true);
        settings.SetReadMode(LiveEventKind.GuardEntry, ReadMode.Manual);
        MessageTimeline timeline = new(timeProvider: new ManualClock());
        ChatView view = CreateView(timeline, settings);
        const string name = "穿过夜空的远方旅行者ListeningToTheOcean123456789";
        LiveMessage guard = Entrance("穿过夜空的...", LiveEventKind.GuardEntry) with
        {
            GuardLevel = 3,
            WealthLevel = 39,
            Medal = new FanMedal("晚风", 41, 3),
            UserId = 7
        };
        timeline.Accept(guard);
        view.Refresh();
        SelectEntrances(view);
        Assert.Equal(guard.Nickname, Assert.Single(view.Feed.Items.Cast<ChatLine>()).Nickname);
        timeline.Accept(Entrance(name) with { UserId = 7 });
        view.Refresh();
        Assert.Equal(name, Assert.Single(view.Feed.Items.Cast<ChatLine>()).Nickname);
        foreach (int width in new[] { 476, 240, 920 })
        {
            Layout(view, width);
            MessageText block = Assert.Single(Elements<MessageText>(view.Feed));
            Run sender = block.Inlines.OfType<Run>().First();
            Assert.Equal(name, sender.Text);
            Assert.Equal(settings.FontSize, sender.FontSize);
            Assert.Equal(TextTrimming.None, block.TextTrimming);
            Assert.Equal(TextWrapping.Wrap, block.TextWrapping);
            Rect last = sender.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
            Assert.InRange(last.Bottom, 1, block.ActualHeight + 1);
            Assert.InRange(last.X, 0, block.ActualWidth + 1);
            Assert.Equal(width < 920, last.Y > sender.FontSize);
            Button read = Elements<Button>(view.Feed).Single(button => button.Name == "MarkRead");
            RowActionProbe.AssertHidden(read);
            Size original = block.RenderSize;
            RowActionProbe.Hover(read, true);
            Assert.True(block.TranslatePoint(new Point(block.ActualWidth, 0), read).X > read.ActualWidth);
            Assert.True(block.IsMeasureValid);
            Assert.Equal(original, block.RenderSize);
            RowActionProbe.Hover(read, false);
            Assert.True(view.Workspace.Actions.PrepareFor(sender));
            view.Workspace.Actions.Dismiss();
        }
    });

    [Fact]
    public Task EntranceBarAndSeparateRowsKeepSenderBadgesPrivateForAnonymousUsers() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new()
        { ShowWealthLevel = false };
        settings.SetEventVisible(LiveEventKind.Enter, true);
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline, 18);
        view.Status(live: true, loggedIn: true);
        LiveMessage sender = Entrance("小夏") with { UserId = 18, WealthLevel = 25 };
        timeline.Accept(sender);
        view.Refresh();
        Assert.Single(view.EntryBadges.Children.OfType<MessageBadge>());
        settings.ShowWealthLevel = true;
        view.Configure(settings, compact: false);
        Assert.Equal(2, view.EntryBadges.Children.Count);
        view.Configure(settings, compact: true);
        Layout(view, 240);
        Assert.Equal("进场", view.EntryAction.Text);
        Rect first = view.EntryName.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        Rect end = view.EntryName.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
        Assert.True(end.X - first.X >= 2 * view.EntryName.FontSize - 1);
        view.Configure(settings, compact: false);
        Assert.Equal("进入了直播间", view.EntryAction.Text);
        timeline.Accept(sender with { UserId = 19, WealthLevel = 12 });
        view.Refresh();
        Assert.Equal("消费等级 12 级", Assert.Single(view.EntryBadges.Children.OfType<WealthBadge>()).ToolTip);
        timeline.Accept(sender with { Nickname = "神秘人", IsAnonymous = true });
        view.Refresh();
        Assert.Equal("神秘人", view.EntryName.Text);
        Assert.Empty(view.EntryBadges.Children);
        SelectEntrances(view);
        Assert.Empty(view.EntryBadges.Children);
        Assert.Equal([true, false, false], view.Feed.Items.Cast<ChatLine>().Select(line => line.IsAnchor));
        Assert.Collection(Elements<MessageText>(view.Feed),
            first => Assert.Equal(["进场", "消费等级 25 级", "主播"], Labels(first)),
            second => Assert.Equal(["进场", "消费等级 12 级"], Labels(second)),
            anonymous => Assert.Equal(["进场"], Labels(anonymous)));
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task SmallWindowKeepsMessagesAndInputVisibleWithCaptionsStatisticsAndEntrance(
        bool compact, bool collapsed) => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { FontSize = 19 };
        settings.SetEventVisible(LiveEventKind.Online, true);
        settings.SetEventVisible(LiveEventKind.Enter, true);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        view.Configure(settings, compact);
        CaptionLayout layout = new(false, compact, true, false, view.ExtraRowsHeight);
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "120", DateTimeOffset.Now)
        {
            Event = LiveEventKind.Online
        });
        timeline.Accept(Entrance("夏"));
        view.Refresh();
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        Assert.Equal(Visibility.Visible, view.StatisticsBar.Visibility);
        double height = layout.MinimumHeight(!collapsed);
        double available = height - 2 - (compact ? 38 : 55) - 26 - 12 -
            (collapsed ? 0 : layout.ListHeight(height, true, false));
        view.Measure(new Size(334, available));
        view.Arrange(new Rect(0, 0, 334, available));
        view.UpdateLayout();
        Assert.True(view.Feed.ActualHeight >= 22);
        Assert.True(view.Composer.TranslatePoint(new Point(0, view.Composer.ActualHeight), view).Y <= available);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.Feed));
        Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(view.Feed));
        Assert.Equal(new VirtualizationCacheLength(0), VirtualizingPanel.GetCacheLength(view.Feed));
        Assert.Equal(ScrollUnit.Pixel, VirtualizingPanel.GetScrollUnit(view.Feed));
    });

    [Theory]
    [InlineData(LiveEventKind.Enter, LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.EntryEffect, LiveEventKind.Enter)]
    public Task OnlyEnabledEntrancesReachTheBarAndHistory(
        LiveEventKind enabled,
        LiveEventKind disabled) => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        ChatView view = CreateView(timeline, settings);
        timeline.Accept(Entrance("未开启", enabled));
        view.Refresh();
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        settings.SetEventVisible(enabled, true);
        view.Configure(settings, compact: false);
        timeline.Accept(Entrance("小夏", enabled, 1));
        timeline.Accept(Entrance("未选中", disabled, 2));
        view.Refresh();
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        Assert.Equal("小夏", view.EntryName.Text);
        Assert.Empty(view.Feed.Items);
        SelectEntrances(view);
        ChatLine line = Assert.Single(view.Feed.Items.Cast<ChatLine>());
        Assert.True(line.IsEntrance);
        Assert.Equal(enabled, line.Event);
        Assert.Equal("小夏", line.Nickname);
        view.Tabs.All.IsChecked = true;
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        settings.SetEventVisible(enabled, false);
        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Entrance].Visibility);
        Assert.Empty(view.Feed.Items);
    });

    [Fact]
    public Task VeryTallEntranceLeavesTheComposerReachableInTheSmallestWindow() => host.RunAsync(() =>
    {
        AppSettings settings = new() { FontSize = 19, ShowWealthLevel = true };
        settings.SetEventVisible(LiveEventKind.GuardEntry, true);
        settings.SetReadMode(LiveEventKind.GuardEntry, ReadMode.Silent);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        view.Configure(settings, compact: true);
        CaptionLayout layout = new(false, true, false, false, view.ExtraRowsHeight);
        double height = layout.MinimumHeight(false) - 2 - 38;
        string name = new('月', 48);
        timeline.Accept(Entrance(name, LiveEventKind.GuardEntry) with { WealthLevel = 15, GuardLevel = 3 });
        view.Refresh();
        view.Measure(new Size(238, height));
        view.Arrange(new Rect(0, 0, 238, height));
        view.UpdateLayout();
        Assert.Equal(name, view.EntryName.Text);
        Assert.InRange(view.Composer.TranslatePoint(new Point(0, view.Composer.ActualHeight), view).Y, 1, height);
        Assert.InRange(view.Feed.ActualHeight, 22, height);
        Assert.InRange(view.EntryScroll.ScrollableHeight, 1, view.EntryText.ActualHeight);
        view.EntryScroll.ScrollToBottom();
        view.UpdateLayout();
        Rect end = view.EntryName.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
        Point edge = view.EntryText.TranslatePoint(end.BottomRight, view.EntryScroll);
        Assert.InRange(edge.Y, 0, view.EntryScroll.ViewportHeight + 1);
        timeline.Accept(Entrance("短昵称", LiveEventKind.GuardEntry, 1) with { GuardLevel = 3 });
        view.Refresh();
        view.UpdateLayout();
        Assert.Equal(0, view.EntryScroll.VerticalOffset);
        Assert.Equal(0, view.EntryScroll.ScrollableHeight);
    });

    [Fact]
    public Task LatestEntranceWrapsAndRespectsNicknameAndRoomChanges() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { FontSize = 19 };
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetEventVisible(LiveEventKind.EntryEffect, true);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        timeline.Accept(Entrance(""));
        view.Refresh();
        Assert.Equal("有观众进入了直播间", view.EntryName.Text + view.EntryAction.Text);
        string name = new('夏', 48);
        timeline.Accept(Entrance(name, LiveEventKind.EntryEffect, 1));
        view.Refresh();
        view.Configure(settings, compact: true);
        Layout(view, 238);
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        Assert.Equal(name, view.EntryName.Text);
        Assert.Equal(TextWrapping.Wrap, view.EntryText.TextWrapping);
        Assert.Equal(TextTrimming.None, view.EntryText.TextTrimming);
        Assert.Equal(view.EntryText.FontSize, view.EntryName.FontSize);
        Rect last = view.EntryName.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
        Assert.True(last.Top > view.EntryName.FontSize);
        Assert.InRange(last.Bottom, 1, view.EntryText.ActualHeight + 1);
        Assert.InRange(last.X, 0, view.EntryText.ActualWidth + 1);
        Assert.Contains("进入", view.EntryAction.Text);
        Assert.True(view.EntryAction.ActualWidth > 0);
        Assert.True(view.EntryAction.TranslatePoint(new Point(view.EntryAction.ActualWidth, 0), view)
            .X <= view.ActualWidth);
        settings.ShowNickname = false;
        view.Configure(settings, compact: true);
        Layout(view, 238);
        Assert.Empty(view.EntryName.Text);
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        Assert.Equal("有观众进入了直播间", view.EntryAction.Text);
        Assert.True(view.EntryAction.ActualWidth > 0);
        settings.ShowNickname = true;
        view.Configure(settings, compact: true);
        Assert.Equal(Visibility.Visible, view.EntryText.Visibility);
        Assert.Equal(name, view.EntryName.Text);
        view.Configure(settings, compact: true, inputOnly: true);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        view.Attach(202, new MessageTimeline());
        view.Status(live: true, loggedIn: true);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        Assert.Empty(view.EntryName.Text);
        SelectEntrances(view);
        Assert.Empty(view.Feed.Items);
    });

    [Fact]
    public Task StoppingOrLosingTheStreamHidesTheBarAndKeepsTheEntranceHistory() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        timeline.Accept(Entrance("小夏"));
        view.Refresh();
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        view.Status(live: true, loggedIn: true, problem: "连接中断");
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        timeline.ClearStatistics();
        view.Status(live: true, loggedIn: true);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        timeline.Accept(Entrance("小冬", second: 1));
        view.Refresh();
        Assert.Equal("小冬", view.EntryName.Text);
        view.Status(live: false, loggedIn: true);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        SelectEntrances(view);
        Assert.Equal(["小夏", "小冬"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Nickname));
    });

    [Fact]
    public Task PausedAllKeepsTheBarAndPausedEntranceTabCountsEachNewEntrance() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetEventVisible(LiveEventKind.EntryEffect, true);
        settings.SetEventVisible(LiveEventKind.Follow, true);
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "小夏", "关注了主播", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.Follow });
        ChatView view = CreateView(timeline, settings);
        view.TogglePause();
        timeline.Accept(Entrance("小秋"));
        timeline.Accept(Entrance("小冬", LiveEventKind.EntryEffect, 1));
        timeline.Accept(new LiveMessage(MessageKind.Chat, "春", "早上好", DateTimeOffset.UnixEpoch));
        view.Refresh();
        Assert.Equal("小冬", view.EntryName.Text);
        Assert.Equal(LiveEventKind.Follow, Assert.Single(view.Feed.Items.Cast<ChatLine>()).Event);
        Assert.Contains("1 条新消息", Assert.IsType<string>(view.Jump.Content));
        view.Jump.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(["关注了主播", "早上好"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Text));
        foreach (MessageTab tab in new[]
        {
            view.Tabs[FeedGroup.Chat],
            view.Tabs[FeedGroup.Gift],
            view.Tabs[FeedGroup.SuperChat],
            view.Tabs[FeedGroup.Interaction]
        })
        {
            tab.IsChecked = true;
            Layout(view);
            Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        }
        Assert.Equal(LiveEventKind.Follow, Assert.Single(view.Feed.Items.Cast<ChatLine>()).Event);
        SelectEntrances(view);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        Assert.Equal([LiveEventKind.Enter, LiveEventKind.EntryEffect],
            view.Feed.Items.Cast<ChatLine>().Select(line => Assert.NotNull(line.Event)));

        view.TogglePause();
        timeline.Accept(Entrance("小春", second: 2));
        timeline.Accept(Entrance("新进场", second: 3));
        view.Refresh();
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        Assert.Contains("2 条新消息", Assert.IsType<string>(view.Jump.Content));
        view.Jump.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(["小春", "新进场"], view.Feed.Items.Cast<ChatLine>().TakeLast(2).Select(line => line.Nickname));
    });

    [Fact]
    public Task RestoringToNarrowModeDoesNotLeaveTheFeedOnAnInvisibleEntranceTab() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        SelectEntrances(view);
        view.Configure(settings, compact: false, inputOnly: true);
        timeline.Accept(Entrance("小秋"));
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小夏", "晚上好", DateTimeOffset.UnixEpoch));
        view.Configure(settings, compact: true);
        Assert.True(view.Tabs.All.IsChecked);
        Assert.Equal("小秋", view.EntryName.Text);
        Assert.Equal("晚上好", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Text);
    });

    [Fact]
    public Task RepeatedLikesStaySeparateAroundEntrancesAndARecalledChat() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetEventVisible(LiveEventKind.Like, true);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        LiveMessage like = new(MessageKind.Interaction, "小夏", "为主播点赞", DateTimeOffset.UnixEpoch,
            UserId: 7)
        { Event = LiveEventKind.Like };
        timeline.Accept(like);
        timeline.Accept(new(MessageKind.Chat, "小冬", "早上好", DateTimeOffset.UnixEpoch, "c1"));
        timeline.Accept(Entrance("小春"));
        timeline.Accept(like);
        view.Refresh();
        Assert.Equal(["为主播点赞", "早上好", "为主播点赞"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Text));
        Assert.Equal("小春", view.EntryName.Text);
        view.TogglePause();
        timeline.Accept(new(MessageKind.ChatRecall, "", "", DateTimeOffset.UnixEpoch, "c1"));
        view.Refresh();
        Assert.Equal(["小夏", "小夏"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Nickname));
        view.Jump.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        view.Tabs[FeedGroup.Interaction].IsChecked = true;
        Layout(view);
        ChatLine[] lines = view.Feed.Items.Cast<ChatLine>().ToArray();
        Assert.Equal(["小夏", "小夏"], lines.Select(line => line.Nickname));
        Assert.Equal(["点赞", "点赞"], lines.Select(line => line.EventLabel));
        Assert.Equal([1L, 4L], lines.Select(line => line.Sequence));
        SelectEntrances(view);
        ChatLine arrival = Assert.Single(view.Feed.Items.Cast<ChatLine>());
        Assert.Equal("小春", arrival.Nickname);
        Assert.Equal("进场", arrival.EventLabel);
        Assert.Equal(3L, arrival.Sequence);
    });

    [Fact]
    public Task BusyEntranceTabKeepsEveryEntranceAndVirtualizesOffscreenRows() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        for (int i = 1; i <= 115; i++)
        {
            timeline.Accept(Entrance($"观众{i}"));
        }

        SelectEntrances(view);
        Assert.Equal(Enumerable.Range(1, 115).Select(i => $"观众{i}"),
            view.Feed.Items.Cast<ChatLine>().Select(line => line.Nickname));
        Assert.InRange(Elements<MessageText>(view.Feed).Count(), 1, 114);
    });

    [Theory]
    [InlineData(LiveEventKind.Enter, "进场")]
    [InlineData(LiveEventKind.EntryEffect, "欢迎")]
    [InlineData(LiveEventKind.GuardEntry, "大航海进场")]
    public Task EachEntranceShowsItsOwnLabelTimeMedalAndPrivacySettings(LiveEventKind kind, string label) =>
        host.RunAsync(() =>
    {
        AppSettings settings = new()
        { ShowTime = true };
        settings.SetEventVisible(kind, true);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline, settings);
        timeline.Accept(Entrance("小夏", kind) with { Medal = new FanMedal("晚风", 12) });
        SelectEntrances(view);
        ChatLine original = Assert.Single(view.Feed.Items.Cast<ChatLine>());

        timeline.Accept(Entrance("小冬", kind, 1) with { Medal = new FanMedal("朝露", 8) });
        view.Refresh();
        Layout(view);
        Assert.Same(original, view.Feed.Items[0]);
        MessageText[] messages = Elements<MessageText>(view.Feed).ToArray();
        Assert.All(messages, message =>
        {
            Assert.Equal(label, Assert.Single(Labels(message)));
            Assert.Equal("进入了直播间", message.Inlines.OfType<Run>().Last().Text);
        });
        Assert.Equal(["小夏", "小冬"], messages.Select(message => message.Inlines.OfType<Run>().First().Text));
        Assert.Equal(["晚风 · 12 级", "朝露 · 8 级"], messages.Select(message =>
            Assert.Single(Badges<MedalBadge>(message)).ToolTip));
        TextBlock[] timestamps = Elements<TextBlock>(view.Feed)
            .Where(item => item.DataContext is ChatLine line && item.Text == line.Time).ToArray();
        IEnumerable<string> expected = Enumerable.Range(0, 2)
            .Select(i => DateTimeOffset.UnixEpoch.AddSeconds(i).ToLocalTime()
                .ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        Assert.Equal(expected, timestamps.Select(item => item.Text));
        Assert.All(timestamps, item => Assert.Equal(Visibility.Visible, item.Visibility));

        settings.ShowNickname = false;
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.All(timestamps, item => Assert.Equal(Visibility.Visible, item.Visibility));
        Assert.All(messages, message =>
        {
            Assert.Single(Badges<MedalBadge>(message));
            Assert.Equal("有观众进入了直播间", Assert.Single(message.Inlines.OfType<Run>()).Text);
        });
        settings.ShowMedals = settings.ShowTime = false;
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.All(timestamps, item => Assert.Equal(Visibility.Collapsed, item.Visibility));
        Assert.All(messages, message =>
        {
            Assert.Empty(Badges<MedalBadge>(message));
            Assert.Equal(label, Assert.Single(Labels(message)));
        });
    });
}
