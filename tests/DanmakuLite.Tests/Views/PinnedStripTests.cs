using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class PinnedStripTests(WpfTestHost host)
{
    private static void Layout(PinnedStrip strip, int width = 244, int height = 300)
    {
        strip.SetAvailableHeight(height);
        strip.Measure(new Size(width, height));
        strip.Arrange(new Rect(0, 0, width, strip.DesiredSize.Height));
        strip.UpdateLayout();
    }

    private static ChatLine Line(int sequence, LiveMessage message) => new(new TimelineEntry(sequence, message));
    private static ChatLine Chat(int sequence) =>
        Line(sequence, new LiveMessage(MessageKind.Chat, "观众", $"消息 {sequence}", DateTimeOffset.UnixEpoch));
    private static HeaderedContentControl Row(PinnedStrip strip, int index = 0) =>
        (HeaderedContentControl)strip.PinnedRows.Children[index];
    private static HeaderedContentControl RowFor(PinnedStrip strip, ChatLine line) =>
        strip.PinnedRows.Children.Cast<HeaderedContentControl>().Single(row => row.DataContext == line);
    private static Button FindButton(HeaderedContentControl row, string name) =>
        (Button)row.Template.FindName(name, row);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public Task CompactLatestPreviewExpandsWithoutLosingScrollPositionOnRoutineUpdates() => host.RunAsync(() =>
    {
        ChatViewModel model = new();
        PinnedStrip strip = new();
        List<ChatLine> lines = Enumerable.Range(1, 10).Reverse().Select(Chat).ToList();
        Assert.Equal(Visibility.Collapsed, strip.Visibility);
        strip.Update(lines, model);
        Layout(strip);
        Assert.Equal(Visibility.Visible, strip.Visibility);
        Assert.Equal("已置顶 10 条", strip.CountLabel.Text);
        Assert.Single(strip.PinnedRows.Children);
        Assert.Same(lines[0], Row(strip).DataContext);
        Assert.True(strip.ActualHeight <= 72);
        Click(strip.ExpandButton);
        Layout(strip);
        Assert.InRange(strip.PinnedRows.Children.Count, 3, 5);
        Assert.True(strip.ActualHeight <= 120);
        Assert.True(strip.PinnedScroll.ScrollableHeight > 0);
        strip.PinnedScroll.ScrollToVerticalOffset(80);
        Layout(strip);
        ChatLine anchor = lines[2];
        HeaderedContentControl top = RowFor(strip, anchor);
        double offset = strip.PinnedScroll.VerticalOffset;
        Assert.True(offset > 0);
        strip.Update(lines.ToArray(), model);
        Layout(strip);
        Assert.Same(top, RowFor(strip, anchor));
        Assert.Equal(offset, strip.PinnedScroll.VerticalOffset);
        lines.Insert(0, Chat(11));
        strip.Update(lines, model);
        Layout(strip);
        Assert.Same(top, RowFor(strip, anchor));
        Assert.Equal(offset + top.ActualHeight, strip.PinnedScroll.VerticalOffset);
        Click(strip.ExpandButton);
        Layout(strip);
        Assert.Single(strip.PinnedRows.Children);
        Assert.Same(lines[0], Row(strip).DataContext);
        strip.Update([], model);
        Assert.Equal(Visibility.Collapsed, strip.Visibility);
        Assert.Empty(strip.PinnedRows.Children);
    });

    [Fact]
    public Task LongPinnedNamesGrowOnlyTheirOwnRowsAndShrinkWhenThePaneWidens() => host.RunAsync(() =>
    {
        const string name = "乘风航行一直到下一个黎明AcrossTheSea123456789";
        ChatLine guard = Line(1, new LiveMessage(MessageKind.Interaction, name, "进入了直播间",
            DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.GuardEntry });
        guard.ReadMode = ReadMode.Manual;
        ChatLine award = Line(2, new LiveMessage(MessageKind.Interaction, "", $"{name}中奖",
            DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.LotteryAward, TextWithoutNames = "1 人中奖" });
        PinnedStrip strip = new();
        ChatViewModel model = new();
        strip.Update([guard, award, Chat(3)], model);
        Layout(strip, 202, 700);
        HeaderedContentControl first = Row(strip);
        TextBlock heading = Assert.IsType<TextBlock>(first.Template.FindName("Heading", first));
        Assert.Equal($"大航海进场  {name}", heading.Text);
        Assert.Equal(TextWrapping.Wrap, heading.TextWrapping);
        Assert.Equal(TextTrimming.None, heading.TextTrimming);
        Assert.True(heading.ActualHeight > 2 * heading.FontSize);
        Assert.True(first.ActualHeight > 40);
        RowActionProbe.AssertHidden(FindButton(first, "MarkRead"));
        Assert.True(heading.ActualWidth > first.ActualWidth - 24);
        Click(strip.ExpandButton);
        Layout(strip, 202, 700);
        HeaderedContentControl second = Row(strip, 1);
        TextBlock body = Assert.IsType<TextBlock>(second.Template.FindName("Preview", second));
        Assert.Equal(award.Text, body.Text);
        Assert.Equal(TextTrimming.None, body.TextTrimming);
        Assert.True(body.ActualHeight > 2 * body.FontSize);
        Assert.Equal(40, Row(strip, 2).ActualHeight);
        Assert.Equal(0, first.TranslatePoint(new Point(0, first.ActualHeight), second).Y, 3);
        double tall = first.ActualHeight;
        Layout(strip, 560, 700);
        Assert.True(first.ActualHeight < tall);
        Assert.Equal(40, first.ActualHeight);
        model.ShowNickname = false;
        Layout(strip, 202, 700);
        Assert.Equal("大航海进场", heading.Text);
        Assert.Equal("1 人中奖", body.Text);
        Assert.Equal(40, first.ActualHeight);
    });

    [Fact]
    public Task VariableHeightPinsRemainVirtualizedAndReachableAtBothEnds() => host.RunAsync(() =>
    {
        PinnedStrip strip = new();
        ChatViewModel model = new();
        ChatLine[] lines = Enumerable.Range(1, MessageTimeline.PinLimit).Select(i =>
            i % 3 == 0 ? Chat(i) : Line(i, new LiveMessage(MessageKind.Chat, new string('舟', 38) + i,
                $"弹幕 {i}", DateTimeOffset.UnixEpoch))).ToArray();
        strip.Update(lines, model);
        Click(strip.ExpandButton);
        Layout(strip, 204);
        double first = Row(strip).ActualHeight;
        Assert.True(first > 40);
        strip.PinnedScroll.ScrollToVerticalOffset(first + 4);
        Layout(strip, 204);
        Assert.Equal(-4, RowFor(strip, lines[1]).TranslatePoint(default, strip.PinnedScroll).Y, 2);
        strip.PinnedScroll.ScrollToBottom();
        Layout(strip, 204);
        Assert.InRange(strip.PinnedRows.Children.Count, 3, 5);
        HeaderedContentControl last = RowFor(strip, lines[^1]);
        Assert.Equal(lines[^1].Nickname, last.Header);
        Assert.True(last.ActualHeight > 40);
        Assert.Equal(strip.PinnedScroll.ScrollableHeight, strip.PinnedScroll.VerticalOffset);
        strip.PinnedScroll.ScrollToTop();
        Layout(strip, 204);
        Assert.Equal(lines[0].Nickname, Row(strip).Header);
        Assert.Equal(first, Row(strip).ActualHeight);
        Assert.Equal(0, Row(strip).TranslatePoint(default, strip.PinnedScroll).Y);
    });

    [Fact]
    public Task ReadingPositionSurvivesReflowOfLongPinnedNames() => host.RunAsync(() =>
    {
        ChatViewModel model = new();
        PinnedStrip strip = new();
        ChatLine[] lines = Enumerable.Range(1, MessageTimeline.PinLimit)
            .Select(i => Line(i, new LiveMessage(MessageKind.Chat, new string('星', 30) + i,
                $"弹幕 {i}", DateTimeOffset.UnixEpoch)))
            .ToArray();
        strip.Update(lines, model);
        Click(strip.ExpandButton);
        Layout(strip, 206);
        for (int i = 0; i < 10; i++)
        {
            HeaderedContentControl row = RowFor(strip, lines[i]);
            double next = strip.PinnedScroll.VerticalOffset + row.ActualHeight;
            strip.PinnedScroll.ScrollToVerticalOffset(next);
            Layout(strip, 206);
        }

        ChatLine anchor = lines[10];
        Assert.Equal(0, RowFor(strip, anchor).TranslatePoint(default, strip.PinnedScroll).Y, 2);
        Layout(strip, 610);
        Assert.Equal(0, RowFor(strip, anchor).TranslatePoint(default, strip.PinnedScroll).Y, 2);
        Layout(strip, 206);
        Assert.Equal(0, RowFor(strip, anchor).TranslatePoint(default, strip.PinnedScroll).Y, 2);
        double intoRow = RowFor(strip, anchor).ActualHeight * .8;
        strip.PinnedScroll.ScrollToVerticalOffset(strip.PinnedScroll.VerticalOffset + intoRow);
        Layout(strip, 206);
        model.ShowNickname = false;
        Layout(strip, 206);
        HeaderedContentControl shortRow = RowFor(strip, anchor);
        Assert.Equal(-shortRow.ActualHeight * .8, shortRow.TranslatePoint(default, strip.PinnedScroll).Y, 2);
    });

    [Fact]
    public Task NewCompactPinStartsAtTheBeginningOfItsName() => host.RunAsync(() =>
    {
        ChatViewModel model = new();
        PinnedStrip strip = new();
        ChatLine TallPin(int i) => Line(i, new LiveMessage(MessageKind.Chat,
            new string('舟', 120) + i, "弹幕", DateTimeOffset.UnixEpoch));
        ChatLine first = TallPin(1);
        strip.Update([first], model);
        Layout(strip, 202);
        strip.PinnedScroll.ScrollToBottom();
        Layout(strip, 202);
        Assert.True(strip.PinnedScroll.VerticalOffset > 0);
        ChatLine latest = TallPin(2);
        strip.Update([latest, first], model);
        Layout(strip, 202);
        Assert.Equal(latest.Nickname, Row(strip).Header);
        Assert.Equal(0, strip.PinnedScroll.VerticalOffset);
    });

    [Fact]
    public Task ScrollingThroughFiftyPinsReusesRowsAndActionsFollowTheCurrentMessage() => host.RunAsync(() =>
    {
        ChatViewModel model = new();
        PinnedStrip strip = new();
        ChatLine[] lines = Enumerable.Range(1, MessageTimeline.PinLimit).Select(Chat).ToArray();
        ChatLine target = lines[20];
        target.ReadMode = ReadMode.Manual;
        target.SetTranslation("滚动之前");
        List<ChatLine> read = [], removed = [];
        strip.ReadRequested += read.Add;
        strip.UnpinRequested += removed.Add;
        strip.Update(lines, model);
        Click(strip.ExpandButton);
        Layout(strip);
        HeaderedContentControl[] rows = strip.PinnedRows.Children.Cast<HeaderedContentControl>().ToArray();
        Assert.InRange(rows.Length, 3, 5);
        Assert.Equal(40 * lines.Length, strip.PinnedScroll.ExtentHeight);
        Assert.DoesNotContain(rows, row => row.DataContext == target);

        strip.PinnedScroll.ScrollToVerticalOffset(20 * 40 + 17);
        Layout(strip);
        Assert.Equal(rows, strip.PinnedRows.Children.Cast<HeaderedContentControl>());
        HeaderedContentControl row = RowFor(strip, target);
        Assert.InRange(row.TranslatePoint(default, strip.PinnedScroll).Y, -18, -16);
        TextBlock preview = Assert.IsType<TextBlock>(row.Template.FindName("Preview", row));
        Assert.Same(target, preview.DataContext);
        Assert.Equal("滚动之前", preview.Text);
        lines[0].SetTranslation("屏外变动");
        Assert.Equal("滚动之前", row.Content);
        target.SetTranslation("滚动之后");
        Assert.Equal("滚动之后", row.Content);
        model.ShowNickname = false;
        Assert.Equal("滚动之后", Assert.IsType<TextBlock>(row.ToolTip).Text);
        Assert.Equal(Visibility.Visible, FindButton(row, "MarkRead").Visibility);
        Click(FindButton(row, "MarkRead"));
        Click(FindButton(row, "Unpin"));
        Assert.Same(target, Assert.Single(read));
        Assert.Same(target, Assert.Single(removed));

        strip.PinnedScroll.ScrollToBottom();
        Layout(strip);
        Assert.Equal(rows, strip.PinnedRows.Children.Cast<HeaderedContentControl>());
        Assert.Same(lines[^1], Row(strip, rows.Length - 1).DataContext);
        Assert.All(rows, item => Assert.Equal(Visibility.Collapsed, FindButton(item, "MarkRead").Visibility));
        Assert.Equal(strip.PinnedScroll.ScrollableHeight, strip.PinnedScroll.VerticalOffset);
        strip.PinnedScroll.ScrollToTop();
        Layout(strip);
        Assert.Equal("屏外变动", Row(strip).Content);
        Assert.Equal("", Row(strip).Header);
    });

    [Fact]
    public Task ViewportHeightControlsTheNumberOfRowsAndCollapseAlwaysShowsTheLatest() => host.RunAsync(() =>
    {
        PinnedStrip strip = new();
        ChatLine[] lines = Enumerable.Range(1, MessageTimeline.PinLimit).Select(Chat).ToArray();
        strip.Update(lines, new ChatViewModel());
        Click(strip.ExpandButton);
        Layout(strip, height: 680);
        Assert.InRange(strip.PinnedRows.Children.Count, 5, 7);
        strip.PinnedScroll.ScrollToVerticalOffset(810);
        Layout(strip, height: 160);
        Assert.InRange(strip.PinnedRows.Children.Count, 1, 3);
        Assert.Same(lines[20], RowFor(strip, lines[20]).DataContext);
        Layout(strip, height: 680);
        Assert.InRange(strip.PinnedRows.Children.Count, 5, 7);
        Assert.Same(lines[24], RowFor(strip, lines[24]).DataContext);
        Click(strip.ExpandButton);
        Layout(strip);
        Assert.Single(strip.PinnedRows.Children);
        Assert.Same(lines[0], Row(strip).DataContext);
        Assert.Equal(0, strip.PinnedScroll.ScrollableHeight);
    });

    [Fact]
    public Task ReadUndoAndUnpinTargetTheCorrectLineInANarrowPane() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(
            MessageKind.SuperChat,
            "观众",
            new string('字', 180),
            DateTimeOffset.UnixEpoch,
            Price: 30));
        ChatLine manual = new(Assert.Single(timeline.Read())) { ReadMode = ReadMode.Manual };
        ChatViewModel model = new();
        PinnedStrip strip = new();
        List<ChatLine> removed = [];
        strip.UnpinRequested += removed.Add;
        strip.ReadRequested += line =>
        {
            timeline.SetRead(line.Entry, !line.IsMarkedRead);
            line.NotifyReadChanged();
        };
        strip.Update([Chat(2), manual], model);
        Click(strip.ExpandButton);
        Layout(strip, 204);
        Assert.Equal(Visibility.Collapsed, FindButton(Row(strip), "MarkRead").Visibility);
        HeaderedContentControl row = Row(strip, 1);
        Button read = FindButton(row, "MarkRead");
        Border stripe = Assert.IsType<Border>(row.Template.FindName("PendingBar", row));
        Grid panel = Assert.IsType<Grid>(row.Template.FindName("PinRow", row));
        Assert.Same(row.FindResource("PendingPanel"), panel.Background);
        Assert.Equal(Visibility.Visible, stripe.Visibility);
        Button unpin = FindButton(row, "Unpin");
        Assert.Contains(manual.Text, Assert.IsType<TextBlock>(row.ToolTip).Text);
        Assert.Equal(Visibility.Visible, read.Visibility);
        Assert.True(read.ActualWidth >= 36);
        RowActionProbe.AssertHidden(unpin);
        RowActionProbe.Hover(unpin, true);
        Assert.True(unpin.TranslatePoint(new Point(unpin.ActualWidth, 0), strip).X <= 204);
        Click(read);
        Assert.True(manual.IsMarkedRead);
        Assert.Equal(Visibility.Hidden, stripe.Visibility);
        Assert.Equal("撤销", read.Content);
        RowActionProbe.Hover(read, false);
        RowActionProbe.AssertHidden(read);
        Click(read);
        Assert.False(manual.IsMarkedRead);
        Assert.Equal(Visibility.Visible, stripe.Visibility);
        Click(unpin);
        Assert.Same(manual, Assert.Single(removed));
    });

    [Fact]
    public Task GiftPictureDoesNotStayOnRecycledPinsOrWhenHidden() => host.RunAsync(() =>
    {
        const string url = "https://s1.hdslb.com/bfs/live/flower.png";
        LiveMessage message = new(MessageKind.Gift, "甲", "小花花", DateTimeOffset.UnixEpoch) { GiftIconUrl = url };
        ChatLine gift = Line(1, message);
        ChatViewModel model = new();
        PinnedStrip strip = new();
        strip.Update([gift], model);
        Layout(strip);
        HeaderedContentControl row = Row(strip);
        EmoticonImage icon = Assert.IsType<EmoticonImage>(row.Template.FindName("GiftIcon", row));
        Assert.Equal(url, icon.Url);
        Assert.Equal(Visibility.Visible, icon.Visibility);
        Assert.DoesNotContain("🎁", (string)row.Header);
        model.ShowGiftIcon = false;
        Layout(strip);
        Assert.Null(icon.Url);
        Assert.Equal(Visibility.Collapsed, icon.Visibility);
        model.ShowGiftIcon = true;
        Layout(strip);
        Assert.Equal(url, icon.Url);
        strip.Update([Chat(2)], model);
        Layout(strip);
        Assert.Null(icon.Url);
        Assert.Equal(Visibility.Collapsed, icon.Visibility);
        strip.Update([Line(3, message with { GiftIconUrl = null })], model);
        Layout(strip);
        Assert.Null(icon.Url);
        Assert.Contains("🎁", (string)row.Header);
    });

    [Fact]
    public Task PreviewAndTooltipRespectNameGiftAndSuperChatSwitches() => host.RunAsync(() =>
    {
        ChatLine gift = Line(
            3,
            new LiveMessage(MessageKind.Gift, "甲", "星星", DateTimeOffset.UnixEpoch, Count: 4, Price: 12)
            { BoxName = "盲盒", BoxUnitPrice = 3 });
        ChatLine sc = Line(2, new LiveMessage(MessageKind.SuperChat, "乙", "加油", DateTimeOffset.UnixEpoch, Price: 30));
        ChatLine welcome = Line(1, new LiveMessage(MessageKind.Interaction, "丙", "欢迎丙", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.EntryEffect });
        ChatViewModel model = new();
        PinnedStrip strip = new();
        strip.Update([gift, sc, welcome], model);
        Click(strip.ExpandButton);
        string Detail(int index) => Assert.IsType<TextBlock>(Row(strip, index).ToolTip).Text;
        Assert.Contains("甲", Detail(0));
        Assert.Contains("× 4", Detail(0));
        Assert.Contains("¥ 12", Detail(0));
        Assert.Contains("来自 盲盒", Detail(0));
        Assert.Contains("SC", Detail(1));
        Assert.Contains("¥ 30", Detail(1));
        Assert.Contains("丙", Detail(2));
        model.ShowNickname = model.ShowGiftCount = model.ShowGiftPrice = model.ShowBlindBox = false;
        model.ShowGiftIcon = model.ShowSuperChatLabel = model.ShowSuperChatPrice = false;
        Assert.Equal("星星", Detail(0));
        Assert.Equal("加油", Detail(1));
        Assert.DoesNotContain("丙", Detail(2));
        Assert.Contains("欢迎", Detail(2));
        Assert.Equal("有观众进入了直播间", Row(strip, 2).Content);
    });
}
