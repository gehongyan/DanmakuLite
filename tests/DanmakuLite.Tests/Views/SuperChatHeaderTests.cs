using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class SuperChatHeaderTests(WpfTestHost host)
{
    private static ChatView Open(AppSettings settings, string nickname = "小夏", decimal price = 30)
    {
        ChatView view = new();
        MessageTimeline timeline = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        view.Status(live: true, loggedIn: true);
        timeline.Accept(new LiveMessage(MessageKind.SuperChat, nickname, "今晚演出顺利！", DateTimeOffset.UnixEpoch,
            "sc", Price: price)
        { Medal = new FanMedal("听歌", 12) });
        view.Refresh();
        return view;
    }

    private static IEnumerable<SuperChatHeader> Headers(DependencyObject parent)
    {
        if (parent is SuperChatHeader header)
        {
            yield return header;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            foreach (SuperChatHeader child in Headers(VisualTreeHelper.GetChild(parent, i)))
            {
                yield return child;
            }
        }
    }

    private static SuperChatHeader Layout(ChatView view, AppSettings settings, int width = 336)
    {
        view.Configure(settings, compact: width < 280);
        view.Measure(new Size(width, 480));
        view.Arrange(new Rect(0, 0, width, 480));
        view.UpdateLayout();
        return Assert.Single(Headers(view.Feed));
    }

    private static Rect Bounds(FrameworkElement element, FrameworkElement parent) =>
        new(element.TranslatePoint(default, parent), element.RenderSize);

    private static void AssertOneRow(SuperChatHeader header)
    {
        Rect label = Bounds(Assert.IsType<Border>(header.Children[0]), header);
        Rect sender = Bounds(Assert.IsType<TimestampPanel>(header.Children[1]), header);
        Rect price = Bounds(Assert.IsType<TextBlock>(header.Children[2]), header);
        Assert.True(label.Width > 0 && sender.Width > 0 && price.Width > 0);
        Assert.True(label.Right < sender.Left && sender.Right < price.Left);
        Assert.InRange(Math.Abs(price.Right - header.ActualWidth), 0, 1);
        static double Center(Rect bounds) => bounds.Top + bounds.Height / 2;
        Assert.InRange(Math.Abs(Center(label) - Center(sender)), 0, 1);
        Assert.InRange(Math.Abs(Center(price) - Center(sender)), 0, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ShortNameAndMedalShareTheCenteredRowWithRightAlignedPrice(bool showTime) => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { ShowTime = showTime };
        SuperChatHeader header = Layout(Open(settings), settings);
        AssertOneRow(header);
        TimestampPanel sender = Assert.IsType<TimestampPanel>(header.Children[1]);
        TextBlock time = Assert.IsType<TextBlock>(sender.Children[0]);
        MessageText name = Assert.IsType<MessageText>(sender.Children[1]);
        Assert.Equal(showTime ? Visibility.Visible : Visibility.Collapsed, time.Visibility);
        Assert.IsType<MedalBadge>(Assert.Single(name.Inlines.OfType<InlineUIContainer>()).Child);
        Assert.Equal("小夏", Assert.Single(name.Inlines.OfType<Run>()).Text);
        Assert.Equal("¥ 30", Assert.IsType<TextBlock>(header.Children[2]).Text);
    });

    [Fact]
    public Task LongSenderGetsTheWholeNextRowAndReturnsToOneLineWhenWidened() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { FontSize = 18 };
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        ChatView view = Open(settings, "今天也想听一首夏天的吉他曲");
        SuperChatHeader header = Layout(view, settings, 248);
        Rect label = Bounds((Border)header.Children[0], header);
        Rect sender = Bounds((TimestampPanel)header.Children[1], header);
        Rect price = Bounds((TextBlock)header.Children[2], header);
        Assert.True(sender.Top > Math.Max(label.Bottom, price.Bottom));
        Assert.InRange(Math.Abs(sender.Left), 0, 1);
        Assert.InRange(Math.Abs(sender.Width - header.ActualWidth), 0, 1);
        Assert.InRange(Math.Abs(price.Right - header.ActualWidth), 0, 1);
        Assert.True(sender.Bottom <= header.ActualHeight);
        AssertOneRow(Layout(view, settings, 680));
    });

    [Fact]
    public Task APriceTooWideToShareWithTheLabelDoesNotOverlapTheSenderOrBody() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { FontSize = 20 };
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Manual);
        SuperChatHeader header = Layout(Open(settings, price: 12345678901234567890m), settings, 240);
        Rect label = Bounds((Border)header.Children[0], header);
        Rect sender = Bounds((TimestampPanel)header.Children[1], header);
        Rect price = Bounds((TextBlock)header.Children[2], header);
        Assert.True(price.Top > label.Bottom);
        Assert.True(sender.Top > price.Bottom);
        Assert.InRange(Math.Abs(price.Right - header.ActualWidth), 0, 1);
        TextBlock body = Assert.IsType<TextBlock>(Assert.IsType<StackPanel>(header.Parent).Children[1]);
        Assert.True(Bounds(body, header).Top > sender.Bottom);
    });

    [Fact]
    public Task ChangingDetailsOnAnExistingMessageLeavesNoEmptyRowOrLeadingGap() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { ShowTime = true };
        ChatView view = Open(settings);
        SuperChatHeader original = Layout(view, settings);
        AssertOneRow(original);
        settings.ShowSuperChatLabel = settings.ShowSuperChatPrice = settings.ShowNickname = false;
        SuperChatHeader header = Layout(view, settings);
        TimestampPanel sender = Assert.IsType<TimestampPanel>(header.Children[1]);
        MessageText name = Assert.IsType<MessageText>(sender.Children[1]);
        Assert.Equal(Visibility.Collapsed, header.Children[0].Visibility);
        Assert.Equal(Visibility.Collapsed, header.Children[2].Visibility);
        Assert.Empty(name.Inlines.OfType<Run>());
        Assert.IsType<MedalBadge>(Assert.Single(name.Inlines.OfType<InlineUIContainer>()).Child);
        Assert.InRange(Math.Abs(Bounds(sender, header).Left), 0, 1);
        settings.ShowMedals = false;
        header = Layout(view, settings);
        sender = Assert.IsType<TimestampPanel>(header.Children[1]);
        Assert.Equal(Visibility.Collapsed, sender.Children[1].Visibility);
        Assert.Equal(Visibility.Visible, sender.Children[0].Visibility);
        Assert.True(header.ActualHeight > 0);

        settings.ShowTime = false;
        header = Layout(view, settings);
        Assert.Equal(0, header.ActualHeight);
        StackPanel card = Assert.IsType<StackPanel>(header.Parent);
        TextBlock body = Assert.IsType<TextBlock>(card.Children[1]);
        Assert.Equal("今晚演出顺利！", body.Text);
        Assert.Equal(0, Bounds(body, card).Top);

        settings.ShowSuperChatPrice = true;
        header = Layout(view, settings);
        Rect price = Bounds((TextBlock)header.Children[2], header);
        Assert.True(price.Width > 0);
        Assert.InRange(Math.Abs(price.Right - header.ActualWidth), 0, 1);
        settings.ShowSuperChatLabel = settings.ShowNickname = settings.ShowMedals = true;
        SuperChatHeader restored = Layout(view, settings);
        Assert.Same(original.DataContext, restored.DataContext);
        AssertOneRow(restored);
    });
}
