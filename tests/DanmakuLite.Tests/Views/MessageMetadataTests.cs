using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Presentation;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MessageMetadataTests(WpfTestHost host)
{
    private static readonly DateTimeOffset SentAt = new(new DateTime(2026, 12, 3, 7, 6, 4, DateTimeKind.Local));

    [Fact]
    public Task LevelsUseDistinctOfficialImagesAndKeepOneSlotWhenRecycled() => host.RunAsync(() =>
    {
        WealthBadge badge = MessageBadge.Wealth(1);
        HashSet<Uri> images = [];
        foreach (int level in Enumerable.Range(1, 80))
        {
            badge.SetWealthLevel(level);
            badge.Measure(new Size(300, 100));
            Assert.Equal(new Size(40, 16), badge.DesiredSize);
            Assert.Equal(36, badge.Width);
            Assert.Equal($"消费等级 {level} 级", AutomationProperties.GetName(badge));
            Uri source = Assert.IsType<Uri>(badge.SourceUri);
            Assert.StartsWith("https://i0.hdslb.com/bfs/live/", source.AbsoluteUri);
            Assert.EndsWith(".png", source.AbsoluteUri);
            Assert.True(images.Add(source));
        }
        Assert.Null(WealthMedalCatalog.Url(0));
        badge.SetWealthLevel(999);
        Assert.Null(badge.SourceUri);
        Assert.Equal("消费等级 999 级", badge.ToolTip);
        badge.Measure(new Size(300, 100));
        Assert.Equal(new Size(40, 16), badge.DesiredSize);
        badge.SetWealthLevel(44);
        Assert.Equal(WealthMedalCatalog.Url(44), badge.Url);
    });

    [Theory]
    [InlineData(12)]
    [InlineData(15)]
    [InlineData(19)]
    public Task BadgesAndTimeAlignWithTheFirstLineForEveryMessageKind(int fontSize) => host.RunAsync(() =>
    {
        LiveMessage chat = new(MessageKind.Chat, "星光", "晚上好", SentAt)
        {
            WealthLevel = 1,
            Medal = new FanMedal("晚风", 18)
        };
        LiveMessage[] messages =
        [
            chat,
            chat with { WealthLevel = 44, Medal = new FanMedal("晚风", 18, 2) },
            chat with
            {
                WealthLevel = 80, Medal = new FanMedal("晚风", 18, 3, "offline:icon"),
                Text = "表情", Emoticons = [new ChatEmoticon("表情", "offline:face")]
            },
            chat with { Kind = MessageKind.Interaction, Event = LiveEventKind.Follow, Text = "关注了主播" },
            chat with { Kind = MessageKind.Gift, Text = "鲜花", Count = 3 },
            chat with { Kind = MessageKind.SuperChat, Price = 30m, Text = "加油" }
        ];
        ChatView view = View(messages, fontSize, 440);
        TimestampPanel[] panels = Panels(view, messages.Length);
        double? medalX = null;
        foreach (TimestampPanel panel in panels)
        {
            TextBlock time = Assert.IsType<TextBlock>(panel.Children[0]);
            Assert.Equal("07:06:04", time.Text);
            WealthBadge wealth = Assert.IsType<WealthBadge>(VisualTreeProbe.Find<WealthBadge>(panel));
            double center = wealth.TranslatePoint(new Point(0, wealth.ActualHeight / 2), panel).Y;
            double stamp = time.TranslatePoint(new Point(0, time.ActualHeight / 2), panel).Y;
            Assert.InRange(Math.Abs(stamp - center), 0, 1);
            MedalBadge medal = Assert.IsType<MedalBadge>(VisualTreeProbe.Find<MedalBadge>(panel));
            if (panel.DataContext is ChatLine { Kind: MessageKind.Chat })
            {
                double left = medal.TranslatePoint(default, panel).X;
                medalX ??= left;
                Assert.Equal(medalX.Value, left, 1);
                if (medal.Child is { } icon)
                {
                    Assert.Equal(left, icon.TranslatePoint(default, panel).X, 1);
                }
            }
        }
    });

    [Theory]
    [InlineData("小满")]
    [InlineData("在有大表情的情况下昵称仍然要完整展示并且时间对齐首行")]
    public Task TimestampFollowsTextWithoutBadgesEvenWhenTheEmoteWraps(string nickname) => host.RunAsync(() =>
    {
        LiveMessage chat = new(MessageKind.Chat, nickname, "表情", SentAt)
        {
            Emoticons = [new ChatEmoticon("表情", "offline:face")]
        };
        TimestampPanel panel = Assert.Single(Panels(View([chat], 15, 264), 1));
        TextBlock time = Assert.IsType<TextBlock>(panel.Children[0]);
        MessageText body = Assert.IsType<MessageText>(VisualTreeProbe.Find<MessageText>(panel));
        Rect first = body.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        double center = body.TranslatePoint(new Point(0, first.Top + first.Height / 2), panel).Y;
        double stamp = time.TranslatePoint(new Point(0, time.ActualHeight / 2), panel).Y;
        Assert.InRange(Math.Abs(stamp - center), 0, 1);
    });

    private static ChatView View(LiveMessage[] messages, int fontSize, int width)
    {
        AppSettings settings = new() { ShowTime = true, ShowWealthLevel = true, FontSize = fontSize };
        settings.SetEventVisible(LiveEventKind.Follow, true);
        MessageTimeline timeline = new();
        foreach (LiveMessage message in messages)
        {
            timeline.Accept(message);
        }
        ChatView view = new();
        view.Configure(settings, false);
        view.Attach(1, timeline);
        view.Status(true, true);
        Size size = new(width, 640);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        return view;
    }

    private static TimestampPanel[] Panels(ChatView view, int count)
    {
        Assert.Equal(count, view.Feed.Items.Count);
        return Enumerable.Range(0, count).Select(index =>
        {
            DependencyObject item = view.Feed.ItemContainerGenerator.ContainerFromIndex(index);
            return Assert.IsType<TimestampPanel>(VisualTreeProbe.Find<TimestampPanel>(item));
        }).ToArray();
    }
}
