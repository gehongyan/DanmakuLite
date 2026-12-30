using System.Windows;
using System.Windows.Automation;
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
public sealed class PinnedFeedTests(WpfTestHost host)
{
    private static void Layout(FrameworkElement element, int width = 380)
    {
        element.Measure(new Size(width, 480));
        element.Arrange(new Rect(0, 0, width, 480));
        element.UpdateLayout();
    }

    private static ChatView Open(MessageTimeline timeline, int width = 380, Action<AppSettings>? configure = null)
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        configure?.Invoke(settings);
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        Layout(view, width);
        return view;
    }

    private static IEnumerable<Button> Buttons(DependencyObject root)
    {
        if (root is Button button)
        {
            yield return button;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (Button child in Buttons(VisualTreeHelper.GetChild(root, i)))
            {
                yield return child;
            }
        }
    }

    private static Button Find(DependencyObject root, string name, ChatLine line) =>
        Buttons(root).Single(b => b.Name == name && b.DataContext == line);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public Task PausedListKeepsTheOriginalRowAndSharesReadAndPinStateWithThePreview() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(new(MessageKind.Chat, "春", "第一条", DateTimeOffset.UnixEpoch));
        timeline.Accept(new(MessageKind.Gift, "夏", "花束", DateTimeOffset.UnixEpoch));
        timeline.Accept(new(MessageKind.Chat, "秋", "第三条", DateTimeOffset.UnixEpoch));
        ChatView view = Open(timeline);
        view.TogglePause();
        MessagePane pane = view.Workspace.For(FeedGroup.Gift);
        ChatLine[] before = pane.Feed.Items.Cast<ChatLine>().ToArray();
        ChatLine gift = before[1];
        Button pin = Find(pane.Feed, "PinMessage", gift);
        RowActionProbe.AssertHidden(pin);
        RowActions actions = RowActionProbe.Layer(pin);
        Button read = Find(pane.Feed, "MarkRead", gift);
        Assert.Equal(82, actions.ActualWidth);
        Assert.Equal(32, read.ActualHeight);
        Assert.Equal(read.ActualHeight, pin.ActualHeight);
        var icon = Assert.IsType<System.Windows.Shapes.Path>(VisualTreeProbe.Find<System.Windows.Shapes.Path>(pin));
        Assert.Null(icon.Fill);
        RowActionProbe.Hover(pin, true);
        Assert.Equal(1, RowActionProbe.Layer(pin).Opacity);
        Assert.True(pin.IsHitTestVisible);
        Click(pin);
        Layout(view);
        Assert.True(pane.Paused);
        Assert.Equal(before, pane.Feed.Items.Cast<ChatLine>());
        Assert.Same(gift, Assert.Single(pane.Pinned));
        Assert.Same(pin.FindResource("Gold"), icon.Fill);
        Assert.True(gift.IsPinned);
        RowActionProbe.Hover(pin, false);
        RowActionProbe.AssertHidden(pin);
        Assert.Equal("取消置顶", AutomationProperties.GetName(pin));
        Assert.Equal(1, view.Tabs.All.Unread);
        Assert.Equal(1, pane.UnreadCount);
        PinnedStrip strip = Assert.IsType<PinnedStrip>(pane.Content.Children[0]);
        Click(Find(strip, "MarkRead", gift));
        Assert.NotNull(Find(pane.Feed, "MarkRead", gift).ContentTemplate);
        Layout(view);
        Assert.Equal(82, actions.ActualWidth);
        Assert.Equal(0, view.Tabs.All.Unread);
        Click(Find(pane.Feed, "MarkRead", gift));
        Assert.Equal("已读", Find(strip, "MarkRead", gift).Content);
        Assert.Equal(1, view.Tabs[FeedGroup.Gift].Unread);
        Click(Find(strip, "Unpin", gift));
        Layout(view);
        RowActionProbe.AssertHidden(pin);
        Assert.Equal(before, pane.Feed.Items.Cast<ChatLine>());
        Assert.Empty(pane.Pinned);
    });

    [Fact]
    public Task AReadPinStaysInTheStripUntilUndoneOrUnpinnedFromTheOriginalRow() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(new(MessageKind.SuperChat, "春", "今晚加油", DateTimeOffset.UnixEpoch, "sc", Price: 30));
        ChatView view = Open(timeline, 760);
        MessagePane pane = view.Workspace.For(FeedGroup.SuperChat);
        ChatLine sc = Assert.Single(pane.Feed.Items.Cast<ChatLine>());
        Click(Find(pane.Feed, "PinMessage", sc));
        view.ToggleUnreadFilter();
        Layout(view, 760);
        Assert.Same(sc, Assert.Single(pane.Pinned));
        Assert.Same(sc, Assert.Single(pane.Feed.Items.Cast<ChatLine>()));
        view.MarkCurrentRead();
        Layout(view, 760);
        Assert.Empty(pane.Feed.Items);
        Assert.Same(sc, Assert.Single(pane.Pinned));
        Assert.Equal(0, view.Tabs.All.Unread);
        timeline.Accept(new(MessageKind.SuperChatDelete, "", "", DateTimeOffset.UnixEpoch, "sc"));
        view.Refresh();
        Assert.True(sc.IsMarkedRead && sc.IsPinned);
        PinnedStrip strip = Assert.IsType<PinnedStrip>(pane.Content.Children[0]);
        Click(Find(strip, "MarkRead", sc));
        Layout(view, 760);
        // 撤回提示为即读，筛选时只计重新标记未读的原 SC。
        Assert.Equal(1, view.Tabs[FeedGroup.SuperChat].Unread);
        Assert.Same(sc, Assert.Single(pane.Feed.Items.Cast<ChatLine>()));
        Assert.Equal(0, view.Tabs[FeedGroup.Interaction].Unread);
        Button pin = Find(pane.Feed, "PinMessage", sc);
        RowActionProbe.AssertHidden(pin);
        RowActionProbe.Hover(pin, true);
        Assert.True(pin.IsHitTestVisible);
        Click(pin);
        RowActionProbe.Hover(pin, false);
        RowActionProbe.AssertHidden(pin);
        Assert.False(sc.IsPinned);
        Assert.Empty(pane.Pinned);
        Assert.Contains(sc, pane.Feed.Items.Cast<ChatLine>());
    });

    [Fact]
    public Task FloatingPanelKeepsItsPinnedRowWhenDockedAndRecalledChatDisappearsFromBothPlaces() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Chat, "夏", "你好", DateTimeOffset.UnixEpoch, "guard")
        { Event = LiveEventKind.GuardChat });
        ChatView view = Open(timeline, 760, settings => settings.SetReadMode(LiveEventKind.GuardChat, ReadMode.Manual));
        Window owner = new()
        { Content = view, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            Layout(view, 760);
            WorkspaceLayout initial = WorkspaceLayout.Create(new(), 2);
            view.Workspace.Edit(initial.Float(FeedGroup.Chat, 50, 50));
            FloatingFeedWindow window = Assert.Single(owner.OwnedWindows.OfType<FloatingFeedWindow>());
            FrameworkElement content = Assert.IsType<FrameworkElement>(window.Content, exactMatch: false);
            Layout(content);
            MessagePane pane = view.Workspace.For(FeedGroup.Chat);
            ChatLine line = Assert.Single(pane.Feed.Items.Cast<ChatLine>());
            Click(Find(pane.Feed, "PinMessage", line));
            Layout(content);
            Assert.Same(line, Assert.Single(pane.Pinned));
            Assert.Same(line, Assert.Single(pane.Feed.Items.Cast<ChatLine>()));
            Assert.Equal(1, view.Tabs[FeedGroup.Chat].Unread);
            view.Workspace.Edit(initial);
            Layout(view, 760);
            pane = view.Workspace.For(FeedGroup.Chat);
            Button restored = Find(pane.Feed, "PinMessage", line);
            RowActionProbe.AssertHidden(restored);
            Assert.Equal("取消置顶", AutomationProperties.GetName(restored));
            Assert.Same(line, Assert.Single(pane.Pinned));
            timeline.Accept(new(MessageKind.ChatRecall, "", "", DateTimeOffset.UnixEpoch, "guard"));
            view.Refresh();
            Assert.Empty(pane.Pinned);
            Assert.Equal(LiveEventKind.Recall, Assert.Single(pane.Feed.Items.Cast<ChatLine>()).Event);
            Assert.Equal(0, view.Tabs[FeedGroup.Chat].Unread);
        }
        finally
        {
            view.Workspace.CloseWindows();
            owner.Close();
        }
    });
}
