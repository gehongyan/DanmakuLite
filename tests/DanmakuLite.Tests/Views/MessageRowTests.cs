using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MessageRowTests(WpfTestHost host)
{
    private static LiveMessage Chat => new(MessageKind.Chat, "小夏", "晚上好", DateTimeOffset.UnixEpoch);

    private static void Move(MessageRow row, bool inside) =>
        row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
        {
            RoutedEvent = inside ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent
        });

    private static void CheckHover(MessageRow row, bool visible) =>
        Assert.Same(visible ? row.FindResource("MessageHover") : Brushes.Transparent, row.Background);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task HoverKeepsTheFeedLayoutAndUsesTheActiveTheme(bool pins) => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(Chat);
        ChatView view = new();
        view.Configure(new AppSettings { ShowMessagePins = pins }, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        Size size = new(340, 380);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        ListBoxItem container = Assert.IsType<ListBoxItem>(view.Feed.ItemContainerGenerator.ContainerFromIndex(0));
        MessageRow row = Assert.IsType<MessageRow>(VisualTreeHelper.GetChild(container, 0));
        Size original = row.RenderSize;
        CheckHover(row, false);
        Move(row, true);
        CheckHover(row, true);
        // WPF 重绘背景会让本行重新排列，但不应重新测量正文或影响外层列表。
        Assert.True(row.IsMeasureValid);
        Assert.True(container.IsMeasureValid && container.IsArrangeValid);
        Assert.All(row.Children.OfType<UIElement>(),
            child => Assert.True(child.IsMeasureValid && child.IsArrangeValid));
        Color dark = Assert.IsType<SolidColorBrush>(row.Background).Color;
        Assert.InRange(dark.A, 1, 16);
        ThemePalette.Apply(view, light: true);
        CheckHover(row, true);
        Color light = Assert.IsType<SolidColorBrush>(row.Background).Color;
        Assert.NotEqual(dark, light);
        Assert.InRange(light.A, 1, 16);
        ThemePalette.Apply(view, light: true, new ThemeColors(Foreground: "#123456"));
        Assert.Equal(Color.FromArgb(12, 0x12, 0x34, 0x56), Assert.IsType<SolidColorBrush>(row.Background).Color);
        Move(row, false);
        CheckHover(row, false);
        view.UpdateLayout();
        Assert.Equal(original, row.RenderSize);
    });

    [Theory]
    [InlineData(MessageKind.Chat, false, false, true)]
    [InlineData(MessageKind.SuperChat, true, true, true)]
    [InlineData(MessageKind.Gift, true, false, true)]
    [InlineData(MessageKind.Gift, false, false, false)]
    [InlineData(MessageKind.Interaction, true, true, false)]
    public Task OnlyRowsWithAvailableActionsRespond(
        MessageKind kind, bool showNickname, bool anonymous, bool visible) => host.RunAsync(() =>
    {
        MessageMenu menu = new(new ChatViewModel { ShowNickname = showNickname });
        LiveMessage message = Chat with { Kind = kind, UserId = 91, IsAnonymous = anonymous };
        MessageRow row = new() { DataContext = new ChatLine(new TimelineEntry(1, message)) };
        menu.Attach(row);
        Move(row, true);
        CheckHover(row, visible);
        Assert.Equal(visible, menu.PrepareFor(row));
        menu.Dismiss();
        CheckHover(row, false);
    });

    [Fact]
    public Task MenuKeepsTheClickedCopyButNeverHighlightsItsReplacement() => host.RunAsync(() =>
    {
        MessageMenu menu = new(new ChatViewModel());
        ChatLine chat = new(new TimelineEntry(1, Chat));
        MessageRow feed = new() { DataContext = chat };
        MessageRow pinned = new() { DataContext = chat };
        StackPanel panel = new() { Children = { feed, pinned } };
        menu.Attach(panel);
        Run text = new(chat.Text);
        feed.Children.Add(new TextBlock(text));
        Move(feed, true);
        Assert.True(menu.PrepareFor(text));
        Move(feed, false);
        Move(pinned, true);
        CheckHover(feed, true);
        CheckHover(pinned, false);
        feed.DataContext = new ChatLine(new TimelineEntry(2, Chat with { Text = "下一条" }));
        CheckHover(feed, false);
        string? copied = null;
        menu.CopyRequested += (value, _) => copied = value;
        MenuItem copy = menu.Items.OfType<MenuItem>().Single(item => Equals("复制文本", item.Header));
        copy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(chat.Text, copied);
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
        Move(pinned, true);
        CheckHover(pinned, true);
        Move(pinned, false);
        CheckHover(pinned, false);
    });

    [Fact]
    public Task PinnedCardKeepsItsPendingBackgroundWhenOnlyTheCopyIsHovered() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        MessageTimeline timeline = new();
        timeline.Accept(Chat with { Kind = MessageKind.Gift, Text = "花束" });
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        Size size = new(380, 480);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        ListBox feed = view.Workspace.For(FeedGroup.Gift).Feed;
        ListBoxItem container = Assert.IsType<ListBoxItem>(feed.ItemContainerGenerator.ContainerFromIndex(0));
        RowActions actions = Assert.IsType<RowActions>(VisualTreeProbe.Find<RowActions>(container));
        Button pin = Assert.Single(actions.Children.OfType<Button>(), button => button.Name == "PinMessage");
        RowActionProbe.Hover(pin, true);
        pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        view.UpdateLayout();

        MessageRow original = Assert.IsType<MessageRow>(VisualTreeHelper.GetChild(container, 0));
        PinnedStrip strip = Assert.IsType<PinnedStrip>(view.Workspace.For(FeedGroup.Gift).Content.Children[0]);
        HeaderedContentControl card = Assert.IsType<HeaderedContentControl>(Assert.Single(strip.PinnedRows.Children));
        MessageRow copy = Assert.IsType<MessageRow>(VisualTreeHelper.GetChild(card, 0));
        Grid pending = Assert.IsType<Grid>(card.Template.FindName("PinRow", card));
        Move(copy, true);
        CheckHover(copy, true);
        CheckHover(original, false);
        Assert.Same(pending.FindResource("PendingPanel"), pending.Background);
        Assert.True(view.Workspace.Actions.PrepareFor(pending));
        Move(copy, false);
        CheckHover(copy, true);
        view.Workspace.Actions.Dismiss();
        CheckHover(copy, false);
        Assert.Same(pending.FindResource("PendingPanel"), pending.Background);
        Assert.False(Assert.IsType<ChatLine>(card.DataContext).IsMarkedRead);
    });

    [Fact]
    public Task EntrancePreviewDoesNotPassOpenMenuHighlightToNextVisitor() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Enter, true);
        MessageTimeline timeline = new();
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        LiveMessage visitor = Chat with { Kind = MessageKind.Interaction, Event = LiveEventKind.Enter };
        timeline.Accept(visitor);
        view.Refresh();
        Move(view.EntryBar, true);
        CheckHover(view.EntryBar, true);
        Assert.True(view.Workspace.Actions.PrepareFor(view.EntryName));
        Move(view.EntryBar, false);
        CheckHover(view.EntryBar, true);
        timeline.Accept(visitor with { Nickname = "小秋", SentAt = visitor.SentAt.AddSeconds(1) });
        view.Refresh();
        Assert.Equal("小秋", view.EntryName.Text);
        CheckHover(view.EntryBar, false);
        view.Workspace.Actions.Dismiss();
    });

    [Fact]
    public Task EntranceAndRecycledRowsRecheckActionsUnderAStationaryPointer() => host.RunAsync(() =>
    {
        MessageMenu menu = new(new ChatViewModel());
        MessageRow row = new() { DataContext = Chat };
        menu.Attach(row);
        Move(row, true);
        CheckHover(row, true);
        row.DataContext = new LiveMessage(MessageKind.Interaction, "", "直播已结束", DateTimeOffset.UnixEpoch);
        CheckHover(row, false);
        row.DataContext = Chat with { Kind = MessageKind.Interaction, Nickname = "", UserId = 42 };
        CheckHover(row, true);
        Assert.True(menu.PrepareFor(row));
        Move(row, false);
        CheckHover(row, true);
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
        CheckHover(row, false);
        Move(row, true);
        row.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        CheckHover(row, false);
        row.DataContext = Chat;
        CheckHover(row, false);
    });
}
