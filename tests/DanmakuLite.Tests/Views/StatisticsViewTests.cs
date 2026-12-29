using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Views;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class StatisticsViewTests(WpfTestHost host)
{
    private static readonly LiveEventKind[] Kinds = Enum.GetValues<LiveEventKind>().Where(MessageTimeline.IsStatistic)
        .ToArray();
    private static readonly string LongName = new('夏', 48);

    private static ChatView Open(MessageTimeline timeline, AppSettings settings)
    {
        foreach (LiveEventKind kind in Kinds)
        {
            settings.SetEventVisible(kind, true);
            Set(timeline, kind, kind == LiveEventKind.Rank ? LongName : "123456789");
        }
        ChatView view = new();
        view.Configure(settings, compact: true);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        return view;
    }

    private static void Set(MessageTimeline timeline, LiveEventKind kind, string value) =>
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", value, DateTimeOffset.UnixEpoch) { Event = kind });

    private static void Layout(ChatView view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
    }

    [Fact]
    public Task NarrowStatisticsWrapWholeFieldsAndScrollToTheLastOne() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        ChatView view = Open(new MessageTimeline(), settings);
        Layout(view, 238, 388);
        ScrollViewer scroll = view.StatisticsScroll;
        Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
        Assert.Equal(0, scroll.ScrollableWidth);
        Assert.Equal(3 * StatisticsPanel.RowHeight, scroll.MaxHeight);
        Assert.InRange(scroll.ViewportHeight, scroll.MaxHeight - 1, scroll.MaxHeight);
        Assert.True(scroll.ScrollableHeight > 0);
        TextBlock[] cells = view.StatisticsText.Children.Cast<TextBlock>().ToArray();
        Assert.Equal(Kinds.Length, cells.Length);
        Assert.All(cells, cell =>
        {
            bool rank = cell.Text == $"高能榜 {LongName}";
            Assert.Equal(rank ? TextWrapping.Wrap : TextWrapping.NoWrap, cell.TextWrapping);
            Assert.Equal(rank ? TextTrimming.None : TextTrimming.CharacterEllipsis, cell.TextTrimming);
            Assert.Equal(cell.Text, cell.ToolTip);
            Assert.True(cell.TranslatePoint(new Point(cell.ActualWidth, 0), scroll).X <= scroll.ViewportWidth + 1);
        });
        TextBlock leader = Assert.Single(cells, cell => cell.Text == $"高能榜 {LongName}");
        Assert.True(leader.ActualHeight > StatisticsPanel.RowHeight * 2);
        scroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
        { RoutedEvent = Mouse.PreviewMouseWheelEvent });
        view.UpdateLayout();
        Assert.True(scroll.VerticalOffset > 0);
        scroll.ScrollToBottom();
        view.UpdateLayout();
        TextBlock last = cells[^1];
        Assert.InRange(last.TranslatePoint(new Point(0, last.ActualHeight), scroll).Y, 1, scroll.ViewportHeight + 1);
        settings.ShowNickname = false;
        view.Configure(settings, compact: true);
        Assert.DoesNotContain(LongName, view.StatisticsText.Text);
        Assert.DoesNotContain(view.StatisticsText.Children.Cast<TextBlock>(),
            cell => cell.ToolTip is string tooltip && tooltip.Contains(LongName));
    });

    [Fact]
    public Task CountersReuseCellsAndOnlyTheAvailableHeightChangesTheRowLimit() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        ChatView view = Open(timeline, new AppSettings());
        double extra = view.ExtraRowsHeight;
        CaptionLayout layout = new(false, true, true, false, extra);
        double available = layout.MinimumHeight(false) - 2 - 38 - 26 - 12;
        Layout(view, 238, available);
        Assert.Equal(StatisticsPanel.RowHeight, view.StatisticsScroll.MaxHeight);
        Assert.True(view.Feed.ActualHeight >= 22);
        Assert.True(view.Composer.TranslatePoint(new Point(0, view.Composer.ActualHeight), view).Y <= available);

        TextBlock[] cells = view.StatisticsText.Children.Cast<TextBlock>().ToArray();
        for (int i = 0; i < 12; i++)
        {
            Set(timeline, LiveEventKind.Online, i % 2 == 0 ? "0" : "123456789");
            view.Refresh();
            view.UpdateLayout();
            Assert.Equal(extra, view.ExtraRowsHeight);
            Assert.Equal(StatisticsPanel.RowHeight, view.StatisticsScroll.MaxHeight);
            Assert.Equal(cells, view.StatisticsText.Children.Cast<TextBlock>());
        }
        Layout(view, 238, 388);
        Assert.Equal(3 * StatisticsPanel.RowHeight, view.StatisticsScroll.MaxHeight);
        Assert.Equal(extra, view.ExtraRowsHeight);
        view.Attach(202, new MessageTimeline());
        Assert.Empty(view.StatisticsText.Children);
        Assert.Equal(Visibility.Collapsed, view.StatisticsBar.Visibility);
    });
}
