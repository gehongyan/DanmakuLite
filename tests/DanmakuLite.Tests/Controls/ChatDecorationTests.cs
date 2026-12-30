using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Presentation;
using DanmakuLite.Tests.Views;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class ChatDecorationTests(WpfTestHost host)
{
    private static readonly LiveMessage Chat = new(MessageKind.Chat, "小舟", "晚安", DateTimeOffset.UnixEpoch,
        UserId: 15)
    {
        WealthLevel = 56,
        Medal = new FanMedal("星海", 27),
        Decoration = new ChatDecoration(true, "title-1275-1", 175)
    };

    [Fact]
    public void ResourceIdsResolveOnlyThroughTheOfficialTable()
    {
        ChatTitle title = Assert.IsType<ChatTitle>(ChatArt.Title("title-1275-1"));
        Assert.Equal("灯火之星", title.Name);
        Assert.Equal(75, title.Width);
        Assert.StartsWith("https://i0.hdslb.com/bfs/live/mlive/", title.ImageUrl);
        Assert.Same(ChatArt.Title("title-1-1"), ChatArt.Title("cake-flour"));
        Assert.NotNull(ChatArt.Title("cake-flour"));
        Assert.Null(ChatArt.Title("https://example.invalid/other.png"));
        Assert.Null(ChatArt.Bubble(int.MaxValue));
        Assert.Equal("https://i0.hdslb.com/bfs/live/19bbe68688bd9dbb6a8a6edc5d0e413f43b5f753.png",
            ChatArt.Bubble(175));
    }

    [Fact]
    public Task EveryPairOfLabelsCanWrapAndANameThatFitsStaysTogether() => host.RunAsync(() =>
    {
        MessageText block = new() { DataContext = Line(Chat), FontSize = 15, ShowWealthLevel = true };
        Layout(block, 460);
        FrameworkElement[] parts = block.Inlines.OfType<InlineUIContainer>()
            .Select(item => Assert.IsAssignableFrom<FrameworkElement>(item.Child)).ToArray();
        Assert.Collection(parts, part => Assert.IsType<WealthBadge>(part), part => Assert.IsType<MedalBadge>(part),
            part => Assert.Equal("房管", AutomationProperties.GetName(part)),
            part => Assert.Equal("灯火之星", Assert.IsType<TitleBadge>(part).ToolTip),
            part => Assert.Equal(Chat.Nickname, NicknameText(Assert.IsType<TextBlock>(part))));
        double[] widths = parts.Select(part => part.DesiredSize.Width).ToArray();
        for (int i = 1; i < parts.Length; i++)
        {
            double available = widths.Take(i + 1).Sum() - 4;
            Layout(block, available);
            double first = Center(parts[0], block);
            Assert.InRange(Math.Abs(Center(parts[i - 1], block) - first), 0, 2);
            Assert.True(Center(parts[i], block) >= first + 10, $"组件 {i} 没有独立换行");
            Assert.InRange(parts[i].TranslatePoint(default, block).X, -0.5, 1);
            Assert.Equal(widths[i], parts[i].DesiredSize.Width, 2);
        }

        Layout(block, 460);
        Assert.InRange(Math.Abs(Center(parts[^1], block) - Center(parts[0], block)), 0, 2);
    });

    [Fact]
    public Task LongNamesWrapWithoutTrimmingInsideRichChat() => host.RunAsync(() =>
    {
        string name = string.Concat(Enumerable.Repeat("Alpha试音", 12));
        MessageText block = new() { DataContext = Line(Chat with { Nickname = name }), FontSize = 15 };
        Layout(block, 148);
        TextBlock nickname = Assert.Single(block.Inlines.OfType<InlineUIContainer>().Select(c => c.Child)
            .OfType<TextBlock>());
        Assert.Equal(name, NicknameText(nickname));
        Assert.Equal(TextTrimming.None, nickname.TextTrimming);
        Assert.InRange(nickname.ActualWidth, 1, block.ActualWidth + 1);
        Assert.True(nickname.ActualHeight > 60);
    });

    [Fact]
    public Task RecycledControlsFollowTheCurrentMessageAndIndependentSwitches() => host.RunAsync(() =>
    {
        ChatViewModel display = new() { ShowWealthLevel = true };
        ChatBody body = new() { Options = display };
        TimestampPanel panel = new()
        {
            Children = { new TextBlock { Visibility = Visibility.Collapsed }, body },
            DataContext = Line(Chat),
            ShowChatBubble = true
        };
        Layout(panel, 460);
        Assert.Collection(body.Children.Cast<UIElement>(),
            item => Assert.IsType<WealthBadge>(item), item => Assert.IsType<MedalBadge>(item),
            item => Assert.Equal("房管", AutomationProperties.GetName(item)), item => Assert.IsType<TitleBadge>(item));
        ChatBubble bubble = Assert.IsType<ChatBubble>(VisualTreeProbe.Find<ChatBubble>(panel));
        Assert.Equal(ChatArt.Bubble(175), bubble.Url);
        Assert.True(bubble.Art.CornerInset > 0);
        display.ShowMedals = display.ShowNickname = false;
        Layout(panel, 460);
        Assert.NotNull(VisualTreeProbe.Find<TitleBadge>(body));
        Assert.NotNull(VisualTreeProbe.Find<MessageBadge>(body));
        display.ShowRoomAdmin = false;
        Layout(panel, 460);
        Assert.Null(VisualTreeProbe.Find<MessageBadge>(body));
        Assert.NotNull(VisualTreeProbe.Find<TitleBadge>(body));
        display.ShowUserTitle = false;
        Layout(panel, 460);
        Assert.Null(VisualTreeProbe.Find<TitleBadge>(body));
        Assert.Same(bubble, VisualTreeProbe.Find<ChatBubble>(panel));
        panel.ShowChatBubble = false;
        Layout(panel, 460);
        Assert.Null(VisualTreeProbe.Find<ChatBubble>(panel));

        display.ShowRoomAdmin = display.ShowUserTitle = panel.ShowChatBubble = true;
        panel.DataContext = Line(Chat with { Decoration = new ChatDecoration(false, "title-111-1", 43) });
        Layout(panel, 460);
        Assert.Equal(0, VisualTreeProbe.Find<ChatBubble>(panel)?.Art.CornerInset);
        Assert.Equal("bilibili Link", VisualTreeProbe.Find<TitleBadge>(panel)?.ToolTip);
        Assert.Null(VisualTreeProbe.Find<MessageBadge>(panel));
        panel.DataContext = Line(Chat with { IsAnonymous = true });
        Layout(panel, 460);
        Assert.Null(VisualTreeProbe.Find<ChatBubble>(panel));
        Assert.Null(VisualTreeProbe.Find<TitleBadge>(panel));
        Assert.Null(VisualTreeProbe.Find<MessageBadge>(panel));
        panel.DataContext = new ChatLine(new TimelineEntry(2, Chat), Chat.UserId);
        Layout(panel, 460);
        Assert.False(((ChatLine)panel.DataContext).IsRoomAdmin);
    });

    private static string NicknameText(TextBlock block) => Assert.IsType<Run>(block.Inlines.FirstInline).Text;

    private static void Layout(FrameworkElement block, double width)
    {
        block.Measure(new Size(width, double.PositiveInfinity));
        block.Arrange(new Rect(0, 0, width, block.DesiredSize.Height));
        block.UpdateLayout();
    }

    private static double Center(FrameworkElement element, FrameworkElement root) =>
        element.TranslatePoint(new Point(0, element.ActualHeight / 2), root).Y;

    private static ChatLine Line(LiveMessage message) => new(new TimelineEntry(1, message));
}
