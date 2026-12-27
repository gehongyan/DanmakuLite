using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class EntranceViewTests(WpfTestHost host)
{
    private static ChatView CreateView(MessageTimeline timeline, AppSettings settings)
    {
        var view = new ChatView();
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

    private static void SelectTab(ChatView view, MessageKind kind)
    {
        var tabs = Assert.IsType<StackPanel>(view.AllTab.Parent).Children.OfType<RadioButton>();
        tabs.Single(tab => Equals(tab.Tag, kind.ToString())).IsChecked = true;
        Layout(view);
    }

    private static LiveMessage Entrance(string name, LiveEventKind kind = LiveEventKind.Enter, int second = 0) =>
        new(MessageKind.Interaction, name, "进入了直播间", DateTimeOffset.UnixEpoch.AddSeconds(second)) { Event = kind };

    private static IEnumerable<T> Elements<T>(DependencyObject root) where T : FrameworkElement
    {
        if (root is T element) yield return element;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Elements<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void Toggle(ChatView view)
    {
        var toggle = Assert.Single(Elements<ToggleButton>(view.Feed), item => item.Name == "EntryToggle");
        toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, toggle.IsChecked != true);
        toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Layout(view);
    }

    private static Border EntryList(ChatView view) =>
        Assert.Single(Elements<Border>(view.Feed), item => item.Name == "EntryList");

    private static ItemsControl Details(ChatView view) =>
        Assert.Single(Elements<ItemsControl>(view.Feed), item => item.Name == "EntryDetails");

    [Fact]
    public Task SingleEntranceAndExpandedRowsKeepTheirOwnSenderBadges() => host.RunAsync(() =>
    {
        var timeline = new MessageTimeline();
        var settings = new AppSettings();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        var view = new ChatView();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline, 18);
        view.Status(live: true, loggedIn: true);
        var sender = Entrance("小夏") with { UserId = 18, WealthLevel = 25 };
        timeline.Accept(sender);
        view.Refresh();
        Assert.Single(view.EntryBadges.Children.OfType<MessageBadge>());
        settings.ShowWealthLevel = true;
        view.Configure(settings, compact: false);
        Assert.Equal(2, view.EntryBadges.Children.Count);
        view.Configure(settings, compact: true);
        Layout(view, 240);
        Assert.Equal("进场", view.EntryAction.Text);
        Assert.True(view.EntryName.ActualWidth >= 2 * view.EntryName.FontSize);
        view.Configure(settings, compact: false);
        Assert.Equal("进入了直播间", view.EntryAction.Text);
        timeline.Accept(sender with { UserId = 19, WealthLevel = 12 });
        view.Refresh();
        Assert.Equal("消费等级 12 级", Assert.Single(view.EntryBadges.Children.OfType<MessageBadge>()).ToolTip);
        SelectTab(view, MessageKind.Interaction);
        Assert.Empty(view.EntryBadges.Children.OfType<MessageBadge>());
        Assert.False(Assert.Single(view.Feed.Items.Cast<ChatLine>()).IsAnchor);
        Toggle(view);
        var details = Details(view);
        Assert.Equal([true, false], details.Items.Cast<ChatLine>().Select(line => line.IsAnchor));
        Assert.Equal(["主播", "Lv.25", "Lv.12"], Elements<MessageBadge>(details)
            .Select(badge => Assert.IsType<TextBlock>(badge.Child).Text));
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task SmallWindowKeepsMessagesAndInputVisibleWithCaptionsStatisticsAndEntrance(
        bool compact, bool collapsed) => host.RunAsync(() =>
    {
        var settings = new AppSettings { FontSize = 19 };
        settings.SetEventVisible(LiveEventKind.Online, true);
        settings.SetEventVisible(LiveEventKind.Enter, true);
        var timeline = new MessageTimeline();
        var view = CreateView(timeline, settings);
        view.Configure(settings, compact);
        var layout = new CaptionLayout(false, compact, true, false, view.ExtraRowsHeight);
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "120", DateTimeOffset.Now) { Event = LiveEventKind.Online });
        timeline.Accept(Entrance("夏"));
        view.Refresh();
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        Assert.Equal(Visibility.Visible, view.StatisticsBar.Visibility);
        var height = layout.MinimumHeight(!collapsed);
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
    public Task OnlyEnabledEntrancesReachTheBarAndHistory(LiveEventKind enabled, LiveEventKind disabled) => host.RunAsync(() =>
    {
        var timeline = new MessageTimeline();
        var settings = new AppSettings();
        var view = CreateView(timeline, settings);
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
        SelectTab(view, MessageKind.Interaction);
        var group = Assert.Single(view.Feed.Items.Cast<ChatLine>());
        Assert.True(group.IsEntranceGroup);
        Assert.Equal(enabled, group.Event);
        Assert.Equal("小夏", Assert.Single(group.Entrances).Nickname);
        view.AllTab.IsChecked = true;
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        settings.SetEventVisible(enabled, false);
        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        SelectTab(view, MessageKind.Interaction);
        Assert.Empty(view.Feed.Items);
    });

    [Fact]
    public Task LatestEntranceReplacesTheSingleLineAndRespectsNicknameAndRoomChanges() => host.RunAsync(() =>
    {
        var settings = new AppSettings { FontSize = 19 };
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetEventVisible(LiveEventKind.EntryEffect, true);
        var timeline = new MessageTimeline();
        var view = CreateView(timeline, settings);
        timeline.Accept(Entrance(""));
        view.Refresh();
        Assert.Equal("有观众进入了直播间", view.EntryName.Text + view.EntryAction.Text);
        var name = new string('夏', 48);
        timeline.Accept(Entrance(name, LiveEventKind.EntryEffect, 1));
        view.Refresh();
        view.Configure(settings, compact: true);
        Layout(view, 238);
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        Assert.Equal(name, view.EntryName.Text);
        Assert.Equal(TextWrapping.NoWrap, view.EntryName.TextWrapping);
        Assert.Equal(TextTrimming.CharacterEllipsis, view.EntryName.TextTrimming);
        Assert.Contains("进入", view.EntryAction.Text);
        Assert.True(view.EntryAction.ActualWidth > 0);
        Assert.True(view.EntryAction.TranslatePoint(new Point(view.EntryAction.ActualWidth, 0), view).X <= view.ActualWidth);
        settings.ShowNickname = false;
        view.Configure(settings, compact: true);
        Layout(view, 238);
        Assert.True(view.EntryName.Visibility == Visibility.Collapsed || view.EntryName.Text.Length == 0);
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        Assert.Equal("有观众进入了直播间", view.EntryAction.Text);
        Assert.True(view.EntryAction.ActualWidth > 0);
        settings.ShowNickname = true;
        view.Configure(settings, compact: true);
        Assert.Equal(Visibility.Visible, view.EntryName.Visibility);
        Assert.Equal(name, view.EntryName.Text);
        view.Configure(settings, compact: true, inputOnly: true);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Visible, view.EntryBar.Visibility);
        view.Attach(202, new MessageTimeline());
        view.Status(live: true, loggedIn: true);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        Assert.Empty(view.EntryName.Text);
        SelectTab(view, MessageKind.Interaction);
        Assert.Empty(view.Feed.Items);
    });

    [Fact]
    public Task StoppingOrLosingTheStreamHidesTheBarAndKeepsTheInteractionHistory() => host.RunAsync(() =>
    {
        var settings = new AppSettings();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        var timeline = new MessageTimeline();
        var view = CreateView(timeline, settings);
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
        SelectTab(view, MessageKind.Interaction);
        Assert.Equal(["小夏", "小冬"], view.Feed.Items.Cast<ChatLine>()
            .SelectMany(line => line.Entrances).Select(line => line.Nickname));
    });

    [Fact]
    public Task OnlyAllShowsTheBarAndOnlyInteractionCountsNewGroupsAsUnread() => host.RunAsync(() =>
    {
        var settings = new AppSettings();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetEventVisible(LiveEventKind.EntryEffect, true);
        var timeline = new MessageTimeline();
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "小夏", "关注了主播", DateTimeOffset.UnixEpoch)
            { Event = LiveEventKind.Follow });
        var view = CreateView(timeline, settings);
        view.Pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        timeline.Accept(Entrance("小秋"));
        timeline.Accept(Entrance("小冬", LiveEventKind.EntryEffect, 1));
        timeline.Accept(new LiveMessage(MessageKind.Chat, "春", "早上好", DateTimeOffset.UnixEpoch));
        view.Refresh();
        Assert.Equal("小冬", view.EntryName.Text);
        Assert.Equal(LiveEventKind.Follow, Assert.Single(view.Feed.Items.Cast<ChatLine>()).Event);
        Assert.Contains("1 条新消息", Assert.IsType<string>(view.Jump.Content));
        view.Jump.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(["关注了主播", "早上好"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Text));
        foreach (var kind in new[] { MessageKind.Chat, MessageKind.Gift, MessageKind.SuperChat, MessageKind.Interaction })
        {
            SelectTab(view, kind);
            Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        }
        var interactions = view.Feed.Items.Cast<ChatLine>().ToArray();
        Assert.Equal(LiveEventKind.Follow, Assert.Single(interactions, line => !line.IsEntranceGroup).Event);
        Assert.Equal([LiveEventKind.Enter, LiveEventKind.EntryEffect],
            interactions.Where(line => line.IsEntranceGroup).Select(line => line.Event!.Value));

        view.Pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        timeline.Accept(Entrance("新进场", second: 12));
        view.Refresh();
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        Assert.Contains("1 条新消息", Assert.IsType<string>(view.Jump.Content));
        view.Jump.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("新进场", Assert.Single(view.Feed.Items.Cast<ChatLine>().Last().Entrances).Nickname);
    });

    [Fact]
    public Task RestoringToNarrowModeDoesNotLeaveTheFeedOnAnInvisibleInteractionTab() => host.RunAsync(() =>
    {
        var settings = new AppSettings();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        var timeline = new MessageTimeline();
        var view = CreateView(timeline, settings);
        SelectTab(view, MessageKind.Interaction);
        view.Configure(settings, compact: false, inputOnly: true);
        timeline.Accept(Entrance("小秋"));
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小夏", "晚上好", DateTimeOffset.UnixEpoch));
        view.Configure(settings, compact: true);
        Assert.True(view.AllTab.IsChecked);
        Assert.Equal("小秋", view.EntryName.Text);
        Assert.Equal("晚上好", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Text);
    });

    [Fact]
    public Task LargeGroupShowsTotalAndMakesTheDetailLimitExplicit() => host.RunAsync(() =>
    {
        var settings = new AppSettings();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        var timeline = new MessageTimeline();
        var view = CreateView(timeline, settings);
        for (int i = 1; i <= 115; i++) timeline.Accept(Entrance($"观众{i}"));
        SelectTab(view, MessageKind.Interaction);
        var line = Assert.Single(view.Feed.Items.Cast<ChatLine>());
        Assert.Equal("115 次", line.EntranceCount);
        Assert.Equal("观众16、观众17等", line.EntranceNames);
        Assert.Empty(Details(view).Items);
        Toggle(view);
        var hint = Assert.Single(Elements<TextBlock>(view.Feed), item => item.Name == "LimitHint");
        Assert.Equal(Visibility.Visible, hint.Visibility);
        Assert.Equal("仅保留最近 100 条", hint.Text);
        Assert.Equal(100, Details(view).Items.Count);
        Toggle(view);
        Assert.Empty(Details(view).Items);
    });

    [Theory]
    [InlineData(LiveEventKind.Enter)]
    [InlineData(LiveEventKind.EntryEffect)]
    public Task GroupDetailsKeepEachViewersTimeAndMedalAndStayExpandedOnArrival(LiveEventKind kind) => host.RunAsync(() =>
    {
        var settings = new AppSettings { ShowTime = true };
        settings.SetEventVisible(kind, true);
        var timeline = new MessageTimeline();
        var view = CreateView(timeline, settings);
        timeline.Accept(Entrance("小夏", kind) with { Medal = new FanMedal("晚风", 12) });
        SelectTab(view, MessageKind.Interaction);
        ChatLine Group() => Assert.Single(view.Feed.Items.Cast<ChatLine>());
        Assert.False(Group().IsExpanded);
        Assert.Equal(Visibility.Collapsed, EntryList(view).Visibility);
        Assert.Empty(Details(view).Items);
        Toggle(view);
        Assert.True(Group().IsExpanded);
        Assert.Equal(Visibility.Visible, EntryList(view).Visibility);
        Assert.Single(Details(view).Items.Cast<ChatLine>());

        timeline.Accept(Entrance("小冬", kind, 1) with { Medal = new FanMedal("朝露", 8) });
        view.Refresh();
        Layout(view);
        Assert.True(Group().IsExpanded);
        var details = Details(view);
        Assert.Equal(Visibility.Visible, EntryList(view).Visibility);
        Assert.Equal(["小夏", "小冬"], details.Items.Cast<ChatLine>().Select(line => line.Nickname));
        var summary = Assert.Single(Elements<TextBlock>(view.Feed), item => item.Name == "NameSummary");
        Assert.Equal("小夏、小冬", summary.Text);
        var messages = Elements<MessageText>(details).ToArray();
        Assert.Equal(["小夏", "小冬"], messages.Select(message => message.Inlines.OfType<Run>().First().Text));
        Assert.Equal(["晚风 · 12 级", "朝露 · 8 级"], messages.Select(message =>
            Assert.IsType<MedalBadge>(Assert.Single(message.Inlines.OfType<InlineUIContainer>()).Child).ToolTip));
        var timestamps = Elements<TextBlock>(details)
            .Where(item => item.DataContext is ChatLine line && item.Text == line.Time).ToArray();
        var expected = Enumerable.Range(0, 2).Select(i => DateTimeOffset.UnixEpoch.AddSeconds(i).ToLocalTime().ToString("HH:mm:ss "));
        Assert.Equal(expected, timestamps.Select(item => item.Text));
        Assert.All(timestamps, item => Assert.Equal(Visibility.Visible, item.Visibility));

        settings.ShowNickname = false;
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Equal("观众进场", summary.Text);
        Assert.All(timestamps, item => Assert.Equal(Visibility.Visible, item.Visibility));
        Assert.All(messages, message =>
        {
            Assert.Single(message.Inlines.OfType<InlineUIContainer>());
            Assert.Equal("有观众进入了直播间", Assert.Single(message.Inlines.OfType<Run>()).Text);
        });
        settings.ShowMedals = settings.ShowTime = false;
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.All(timestamps, item => Assert.Equal(Visibility.Collapsed, item.Visibility));
        Assert.All(messages, message => Assert.Empty(message.Inlines.OfType<InlineUIContainer>()));
        Toggle(view);
        Assert.False(Group().IsExpanded);
        Assert.Equal(Visibility.Collapsed, EntryList(view).Visibility);
        Assert.Empty(Details(view).Items);
    });
}
