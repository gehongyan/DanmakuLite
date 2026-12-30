using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ReadModeTests(WpfTestHost host)
{
    private static ChatView Open(MessageTimeline timeline, AppSettings settings)
    {
        settings.ChatLayout = new ChatLayout { Columns = 1 };
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        Layout(view);
        return view;
    }

    private static void Layout(ChatView view, int width = 336)
    {
        view.Refresh();
        view.Measure(new Size(width, 388));
        view.Arrange(new Rect(0, 0, width, 388));
        view.UpdateLayout();
    }

    private static LiveMessage Message(MessageKind kind, LiveEventKind? activity = null, string? id = null) =>
        new(kind, "小夏", "你好", DateTimeOffset.UnixEpoch, id) { Event = activity };

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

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

    private static Button MarkRead(ChatView view) =>
        Assert.Single(Elements<Button>(view.Feed), button => button.Name == "MarkRead");

    private static void AssertCounts(ChatView view, int chat = 0, int gifts = 0, int sc = 0,
        int guards = 0, int entrances = 0, int interactions = 0)
    {
        Assert.Equal(chat, view.Tabs[FeedGroup.Chat].Unread);
        Assert.Equal(gifts, view.Tabs[FeedGroup.Gift].Unread);
        Assert.Equal(sc, view.Tabs[FeedGroup.SuperChat].Unread);
        Assert.Equal(guards, view.Tabs[FeedGroup.Guard].Unread);
        Assert.Equal(entrances, view.Tabs[FeedGroup.Entrance].Unread);
        Assert.Equal(interactions, view.Tabs[FeedGroup.Interaction].Unread);
        Assert.Equal(chat + gifts + sc + guards + entrances + interactions, view.Tabs.All.Unread);
    }

    [Fact]
    public Task SwitchingFromViewerToStreamerUsesTheDefaultReadModeOfEachExistingMessage() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Follow, true);
        MessageTimeline timeline = new();
        ChatView view = Open(timeline, settings);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        timeline.Accept(Message(MessageKind.Gift));
        timeline.Accept(Message(MessageKind.SuperChat));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Guard));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Follow));
        Layout(view);
        AssertCounts(view);
        view.Tabs.All.IsChecked = true;
        Layout(view);
        Assert.Equal(4, view.Feed.Items.Count);
        Assert.DoesNotContain(Elements<Button>(view.Feed), button => button.Name == "MarkRead");
        Assert.False(view.HasReadAction);

        settings.SwitchPreset("主播");
        view.Configure(settings, false);
        Layout(view);
        AssertCounts(view, gifts: 1, sc: 1, guards: 1);
        Assert.Equal([true, true, true, false], view.Feed.Items.Cast<ChatLine>().Select(line => line.CanMarkRead));
        view.MarkCurrentRead();
        AssertCounts(view);
        settings.SwitchPreset("观众");
        view.Configure(settings, false);
        Layout(view);
        AssertCounts(view);
        Assert.Equal(4, view.Feed.Items.Count);
        Assert.DoesNotContain(Elements<Button>(view.Feed), button => button.Name == "MarkRead");
        Assert.Empty(settings.EventReadModes);
    });

    [Fact]
    public Task OnlyTheLatestArrivalActuallyShownInThePreviewIsRead() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetReadMode(LiveEventKind.Enter, ReadMode.OnDisplay);
        ChatView view = Open(timeline, settings);
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Enter));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Enter) with { Nickname = "小秋" });
        Layout(view);
        Assert.Equal("小秋", view.EntryName.Text);
        AssertCounts(view, entrances: 1);
        view.Tabs[FeedGroup.Entrance].IsChecked = true;
        Assert.Equal(2, view.Feed.Items.Count);
        AssertCounts(view);
    });

    [Fact]
    public Task ExpiredUnreadRowsDoNotLeaveStaleBadges() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new(2);
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        ChatView view = Open(timeline, settings);
        timeline.Accept(Message(MessageKind.Gift));
        Layout(view);
        AssertCounts(view, gifts: 1);
        timeline.Accept(Message(MessageKind.Chat));
        timeline.Accept(Message(MessageKind.Chat));
        Layout(view);
        AssertCounts(view);
    });

    [Fact]
    public Task DisplayInAnyTabReadsTheSameMessagesAcrossAllTabs() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.OnDisplay);
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.OnDisplay);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.OnDisplay);
        settings.SetEventVisible(LiveEventKind.Follow, true);
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.OnDisplay);
        ChatView view = Open(timeline, settings);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        timeline.Accept(Message(MessageKind.Chat));
        timeline.Accept(Message(MessageKind.Gift));
        timeline.Accept(Message(MessageKind.SuperChat));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Follow));
        Layout(view);
        Assert.True(Assert.Single(view.Feed.Items.Cast<ChatLine>()).Seen);
        AssertCounts(view, gifts: 1, sc: 1, interactions: 1);

        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Layout(view);
        AssertCounts(view, sc: 1, interactions: 1);
        Assert.DoesNotContain(Elements<Button>(view.Feed), b => b.Name == "MarkRead");
        view.Tabs.All.IsChecked = true;
        Layout(view);
        AssertCounts(view);
        Assert.All(view.Feed.Items.Cast<ChatLine>(), row => Assert.True(row.Seen));
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        Layout(view);
        AssertCounts(view);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PauseRetainsNewMessagesAndSilentModeOnlyHidesBadges(bool silent) => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        if (!silent)
        {
            settings.SetReadMode(LiveEventKind.Chat, ReadMode.OnDisplay);
            settings.SetReadMode(LiveEventKind.Gift, ReadMode.OnDisplay);
        }
        ChatView view = Open(timeline, settings);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        view.TogglePause();
        timeline.Accept(Message(MessageKind.Chat));
        timeline.Accept(Message(MessageKind.Gift));
        Layout(view);
        Assert.Empty(view.Feed.Items);
        AssertCounts(view, chat: silent ? 0 : 1, gifts: silent ? 0 : 1);
        Assert.Equal(Visibility.Visible, view.Jump.Visibility);
        Assert.Contains("1 条新消息", Assert.IsType<string>(view.Jump.Content));
        Click(view.Jump);
        Layout(view);
        Assert.Single(view.Feed.Items.Cast<ChatLine>());
        AssertCounts(view, gifts: silent ? 0 : 1);
        Assert.Equal(Visibility.Collapsed, view.Jump.Visibility);
    });

    [Theory]
    [InlineData(MessageKind.Gift, LiveEventKind.Gift)]
    [InlineData(MessageKind.SuperChat, LiveEventKind.SuperChat)]
    [InlineData(MessageKind.Interaction, LiveEventKind.Guard)]
    [InlineData(MessageKind.Interaction, LiveEventKind.GuardRenew)]
    [InlineData(MessageKind.Interaction, LiveEventKind.GuardEntry)]
    [InlineData(MessageKind.Chat, LiveEventKind.GuardChat)]
    [InlineData(MessageKind.Chat, LiveEventKind.GuardEmoticonChat)]
    [InlineData(MessageKind.Interaction, LiveEventKind.Enter)]
    [InlineData(MessageKind.Interaction, LiveEventKind.EntryEffect)]
    public Task ReadMarksRemoveTheHighlightWithoutDimmingAndCanBeUndoneFromAnotherTab(
        MessageKind kind, LiveEventKind activity) => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.SetReadMode(activity, ReadMode.Manual);

        MessageTimeline timeline = new();
        ChatView view = Open(timeline, settings);
        timeline.Accept(Message(kind, activity));
        Layout(view);
        MessageTab category = kind switch
        {
            MessageKind.Chat => view.Tabs[FeedGroup.Chat],
            MessageKind.Gift => view.Tabs[FeedGroup.Gift],
            MessageKind.SuperChat => view.Tabs[FeedGroup.SuperChat],
            _ when activity is LiveEventKind.Guard or LiveEventKind.GuardRenew => view.Tabs[FeedGroup.Guard],
            _ => view.Tabs[FeedGroup.Entrance]
        };
        ChatLine line = Assert.Single(view.Feed.Items.Cast<ChatLine>());
        Assert.True(line.CanMarkRead);
        Assert.False(line.IsMarkedRead);
        Assert.Equal(Visibility.Collapsed, view.EntryBar.Visibility);
        Assert.Equal(1, category.Unread);
        Assert.Equal(1, view.Tabs.All.Unread);
        Button button = MarkRead(view);
        Assert.Equal("已读", button.Content);
        Assert.True(button.ActualWidth >= 48 && button.ActualHeight >= 30);
        Click(button);
        Layout(view);
        Assert.True(line.IsMarkedRead);
        AssertCounts(view);

        category.IsChecked = true;
        Layout(view);
        Assert.True(Assert.Single(view.Feed.Items.Cast<ChatLine>()).IsMarkedRead);
        Button undo = MarkRead(view);
        Assert.Equal("已读", undo.Content);
        Assert.NotNull(undo.ContentTemplate);
        Assert.Single(Elements<System.Windows.Shapes.Path>(undo), icon => icon.Name == "ReceiptCheck");
        RowActionProbe.AssertHidden(undo);
        ContentPresenter body = Assert.Single(Elements<ContentPresenter>(view.Feed), item =>
            item.Name == "MessageBody");
        Border row = Assert.Single(Elements<Border>(view.Feed), item => item.Name == "Row");
        Border stripe = Assert.Single(Elements<Border>(row), item => item.Name == "PendingBar");
        Assert.Equal(Visibility.Hidden, stripe.Visibility);
        Assert.Equal(0, body.TranslatePoint(default, row).X);
        Size previousSize = row.RenderSize;
        double fullWidth = body.ActualWidth;
        Assert.Equal(row.ActualWidth, fullWidth, 2);
        Point previousButton = undo.TranslatePoint(default, row);
        Assert.Equal(Colors.Transparent, Assert.IsType<SolidColorBrush>(row.Background).Color);
        Assert.Equal(1d, body.Opacity);
        Click(undo);
        Layout(view);
        Assert.Same(row.FindResource("PendingPanel"), row.Background);
        Assert.Equal(Visibility.Visible, stripe.Visibility);
        Assert.Equal(7, body.TranslatePoint(default, row).X);
        Assert.Equal(fullWidth - 7, body.ActualWidth, 2);
        Assert.Equal(fullWidth, body.TranslatePoint(new Point(body.ActualWidth, 0), row).X, 2);
        Assert.Equal(previousSize, row.RenderSize);
        Assert.Equal(previousButton, undo.TranslatePoint(default, row));
        Assert.Same(row.FindResource("Gold"), stripe.Background);
        RowActionProbe.AssertHidden(undo);
        Assert.Null(undo.ContentTemplate);
        Assert.Equal(1d, body.Opacity);
        Assert.Equal(1, category.Unread);
        view.Tabs.All.IsChecked = true;
        Layout(view);
        Assert.Equal(1, view.Tabs.All.Unread);
        Assert.False(Assert.Single(view.Feed.Items.Cast<ChatLine>()).IsMarkedRead);
    });

    [Fact]
    public Task StreamerReadsOrdinaryChatAndFollowsOnDisplayByDefault() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        ChatView view = Open(timeline, settings);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        timeline.Accept(Message(MessageKind.Chat));
        timeline.Accept(Message(MessageKind.Interaction, LiveEventKind.Follow));
        Layout(view);
        AssertCounts(view, chat: 1, interactions: 1);
        view.Tabs.All.IsChecked = true;
        Layout(view);
        Assert.Equal(2, view.Feed.Items.Count);
        Assert.All(view.Feed.Items.Cast<ChatLine>(), row => Assert.False(row.CanMarkRead));
        Assert.DoesNotContain(Elements<Button>(view.Feed), b => b.Name == "MarkRead");
        AssertCounts(view);
    });

    [Fact]
    public Task ScRecallKeepsTheOriginalPendingAndChangingRoomsClearsReadMarks() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.SuperChatRecall, false);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        MessageTimeline timeline = new();
        ChatView view = Open(timeline, settings);
        timeline.Accept(Message(MessageKind.SuperChat, id: "sc"));
        timeline.Accept(Message(MessageKind.Gift, id: "gift"));
        Layout(view);
        AssertCounts(view, gifts: 1, sc: 1);
        view.TogglePause();
        timeline.Accept(Message(MessageKind.SuperChatDelete, id: "sc"));
        Layout(view);
        Assert.Equal(["sc", "gift"], view.Feed.Items.Cast<ChatLine>().Select(line => line.Id));
        AssertCounts(view, gifts: 1, sc: 1);
        settings.SetEventVisible(LiveEventKind.Gift, false);
        view.Configure(settings, compact: false);
        Layout(view);
        Assert.Equal("sc", Assert.Single(view.Feed.Items.Cast<ChatLine>()).Id);
        AssertCounts(view, sc: 1);
        Click(MarkRead(view));
        AssertCounts(view);
        settings.SetEventVisible(LiveEventKind.Gift, true);
        view.Configure(settings, compact: false);
        Layout(view);
        AssertCounts(view, gifts: 1);
        view.MarkCurrentRead();
        timeline.Accept(Message(MessageKind.SuperChat));
        Layout(view);
        AssertCounts(view, sc: 1);

        MessageTimeline next = new();
        view.Attach(102, next);
        next.Accept(Message(MessageKind.Gift, id: "gift"));
        Layout(view);
        AssertCounts(view, gifts: 1);
        Assert.False(Assert.Single(view.Feed.Items.Cast<ChatLine>()).IsMarkedRead);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ShortScTabKeepsTheSameSpacingAsOtherVisibleTabs(bool unread) => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        MessageTimeline timeline = new();
        ChatView view = Open(timeline, settings);
        view.Tabs[FeedGroup.SuperChat].IsChecked = true;
        if (unread)
        {
            timeline.Accept(Message(MessageKind.SuperChat));
        }

        Layout(view, 480);
        Assert.Equal(unread ? 1 : 0, view.Tabs[FeedGroup.SuperChat].Unread);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Entrance].Visibility);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Interaction].Visibility);

        double? previousEnd = null;
        foreach (MessageTab tab in view.Tabs.Strip.Children.OfType<MessageTab>().Where(t =>
            t.Visibility == Visibility.Visible))
        {
            ContentPresenter label = Assert.Single(Elements<ContentPresenter>(tab));
            Border badge = Assert.IsType<Border>(tab.Template.FindName("Badge", tab));
            double left = label.TranslatePoint(default, view.Tabs.Strip).X;
            if (previousEnd is { } end)
            {
                Assert.InRange(left - end, 13, 15);
            }

            FrameworkElement last = tab.Unread == 0 ? label : badge;
            previousEnd = last.TranslatePoint(new Point(last.ActualWidth, 0), view.Tabs.Strip).X;
        }
    });

    [Theory]
    [InlineData(336)]
    [InlineData(240)]
    public Task ThreeDigitBadgesFitTheirOwnTabsWithoutCoveringTheLabel(int width) => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.OnDisplay);
        ChatView view = Open(timeline, settings);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        for (int i = 0; i < 123; i++)
        {
            timeline.Accept(Message(MessageKind.Gift));
        }

        Layout(view, width);
        AssertCounts(view, gifts: 123);
        foreach (MessageTab? tab in new[] { view.Tabs.All, view.Tabs[FeedGroup.Gift] })
        {
            Border badge = Assert.IsType<Border>(tab.Template.FindName("Badge", tab));
            Assert.Equal(Visibility.Visible, badge.Visibility);
            Assert.Equal(Color.FromRgb(0xC8, 0x2B, 0x50), Assert.IsType<SolidColorBrush>(badge.Background).Color);
            TextBlock number = Assert.Single(Elements<TextBlock>(badge));
            Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(number.Foreground).Color);
            Assert.Equal("123", number.Text);
            Assert.True(number.ActualWidth > 0 && number.DesiredSize.Width <= badge.ActualWidth);
            ContentPresenter label = Assert.Single(Elements<ContentPresenter>(tab));
            Rect badgeBounds = new(badge.TranslatePoint(default, tab), badge.RenderSize);
            Rect textBounds = new(label.TranslatePoint(default, tab), label.RenderSize);
            Assert.True(badgeBounds.Left >= -1 && badgeBounds.Right <= tab.ActualWidth + 1,
                $"{tab.Name} width {tab.ActualWidth}, badge {badgeBounds}, label {textBounds}");
            Assert.True(badgeBounds.Top >= -1 && badgeBounds.Bottom <= tab.ActualHeight + 1);
            Assert.True(Rect.Intersect(badgeBounds, textBounds).Width <= 0);
        }
    });

    [Fact]
    public Task NarrowSingleColumnScrollsToEveryCategoryWithoutExtraActions() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        ChatView view = Open(new MessageTimeline(), settings);
        Layout(view, 240);
        Assert.Empty(Elements<Button>(view.Tabs));
        Assert.Equal(Visibility.Visible, view.Tabs.Visibility);
        Assert.Equal(new[]
        {
            view.Tabs.All,
            view.Tabs[FeedGroup.Chat],
            view.Tabs[FeedGroup.Gift],
            view.Tabs[FeedGroup.SuperChat],
            view.Tabs[FeedGroup.Guard],
                view.Tabs[FeedGroup.Entrance],
                view.Tabs[FeedGroup.Interaction],
                view.Tabs[FeedGroup.Activity],
                view.Tabs[FeedGroup.Room]
                },
            view.Tabs.Strip.Children.OfType<MessageTab>().Where(t => t.Visibility == Visibility.Visible));
        Assert.True(view.Tabs.Scroll.ScrollableWidth > 0);
        MouseWheelEventArgs wheel = new(Mouse.PrimaryDevice, 0, -120)
        { RoutedEvent = Mouse.PreviewMouseWheelEvent };
        view.Tabs.Scroll.RaiseEvent(wheel);
        view.UpdateLayout();
        Assert.True(wheel.Handled);
        Assert.True(view.Tabs.Scroll.HorizontalOffset > 0);
        view.Tabs.Scroll.ScrollToRightEnd();
        view.UpdateLayout();
        MessageTab last = view.Tabs[FeedGroup.Room];
        Assert.True(last.TranslatePoint(default, view.Tabs.Scroll).X >= -1);
        Assert.True(last.TranslatePoint(new Point(last.ActualWidth, 0), view.Tabs.Scroll)
            .X <= view.Tabs.Scroll.ActualWidth + 1);
    });
}
