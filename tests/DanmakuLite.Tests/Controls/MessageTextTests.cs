using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Tests.Views;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class MessageTextTests(WpfTestHost host)
{
    private static ChatLine Line(LiveMessage message) => new(new TimelineEntry(1, message));
    private static IEnumerable<string> Runs(MessageText block) => block.Inlines.OfType<Run>().Select(run => run.Text);

    [Fact]
    public Task RecycledChatUpdatesTextAndBadgesWithoutLeakingSenderDetails() => host.RunAsync(() =>
    {
        FanMedal first = new("星光", 12, ColorStart: "#33445599", ColorEnd: "#558877EE");
        LiveMessage message = new(MessageKind.Chat, "旧昵称", "旧消息", DateTimeOffset.UnixEpoch)
        {
            Medal = first,
            WealthLevel = 24
        };
        MessageText block = new() { ShowWealthLevel = true, DataContext = Line(message) };
        UIElement[] Badges() => block.Inlines.OfType<InlineUIContainer>()
            .Select(inline => inline.Child).Where(child => child is not TextBlock).ToArray();
        Run Nickname()
        {
            TextBlock text = Assert.Single(block.Inlines.OfType<InlineUIContainer>()
                .Select(inline => inline.Child).OfType<TextBlock>());
            return Assert.IsType<Run>(text.Inlines.FirstInline);
        }
        UIElement[] before = Badges();
        Inline body = block.Inlines.LastInline;
        Run nickname = Nickname();
        LiveMessage next = message with
        {
            Medal = first with { Name = "晚风", Level = 33 },
            WealthLevel = 18,
            Nickname = "新昵称",
            Text = "新消息",
            TextWithoutNames = "隐藏后的消息"
        };
        block.DataContext = Line(next);
        Assert.Same(nickname, Nickname());
        Assert.Equal("新昵称", nickname.Text);
        Assert.Same(body, block.Inlines.LastInline);
        Assert.Equal(before, Badges());
        Assert.Equal(["  ", "新消息"], Runs(block));
        Assert.Equal(["消费等级 18 级", "晚风 · 33 级"], Badges().Select(AutomationProperties.GetName));
        Assert.Equal("晚风 · 33 级", Assert.IsType<MedalBadge>(before[1]).ToolTip);

        block.DataContext = Line(next with { Medal = first with { ColorStart = "#775533AA" } });
        Assert.NotSame(before[1], Badges()[1]);
        block.ShowNickname = false;
        block.ShowMedals = false;
        block.DataContext = Line(next with { WealthLevel = 0 });
        Assert.Empty(Badges());
        Assert.Equal(["隐藏后的消息"], Runs(block));
        block.DataContext = null;
        Assert.Empty(block.Inlines);
    });

    [Fact]
    public Task RecycledRowLooksLikeANewRowAcrossContentChanges() => host.RunAsync(() =>
    {
        static byte[] Render(MessageText row)
        {
            const int width = 290, height = 130;
            row.Measure(new Size(width, height));
            row.Arrange(new Rect(0, 0, width, height));
            row.UpdateLayout();
            RenderTargetBitmap target = new(width, height, 96, 96, PixelFormats.Pbgra32);
            target.Render(row);
            byte[] pixels = new byte[width * height * 4];
            target.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        MessageText recycled = new() { ShowWealthLevel = true };
        LiveMessage original = new(MessageKind.Chat, "观众甲", "晚上好", DateTimeOffset.UnixEpoch)
        {
            WealthLevel = 10,
            Medal = new FanMedal("晚风", 21)
        };
        LiveMessage[] messages =
        [
            original,
            original with { Nickname = "新观众", Text = "另一条较长的文字弹幕", WealthLevel = 22 },
            original with { Medal = new FanMedal("星光", 7), WealthLevel = 3 },
            original with { Medal = new FanMedal("晚风", 3, 2, ColorStart: "#21457799") },
            original with { Medal = null, WealthLevel = 0 },
            original with { Event = LiveEventKind.Mirror },
            original with { Kind = MessageKind.Gift, Text = "鲜花" },
            original with { Kind = MessageKind.SuperChat },
            original
        ];
        foreach (LiveMessage message in messages)
        {
            ChatLine line = Line(message);
            recycled.DataContext = line;
            MessageText fresh = new() { ShowWealthLevel = true, DataContext = line };
            byte[] expected = Render(fresh);
            Assert.Contains(expected, value => value != 0);
            Assert.True(expected.AsSpan().SequenceEqual(Render(recycled)), $"复用后渲染不一致，类型 {message.Kind}");
        }
    });

    [Fact]
    public Task HostAndWealthPrecedeTheMedalAndAreIndependentOfNameVisibility() => host.RunAsync(() =>
    {
        LiveMessage message = new(MessageKind.Chat, "小夏", "大家晚上好", DateTimeOffset.UnixEpoch, UserId: 18)
        { Medal = new FanMedal("晚间", 12), WealthLevel = 36 };
        MessageText block = new()
        { DataContext = new ChatLine(new TimelineEntry(1, message), 18) };
        IEnumerable<string> Badges() => block.Inlines.OfType<InlineUIContainer>()
            .Where(container => container.Child is not TextBlock)
            .Select(container => AutomationProperties.GetName(container.Child));
        Assert.Equal(["主播", "晚间 · 12 级"], Badges());
        block.ShowWealthLevel = true;
        Assert.Equal(["主播", "消费等级 36 级", "晚间 · 12 级"], Badges());
        block.ShowMedals = block.ShowNickname = false;
        Assert.Equal(["主播", "消费等级 36 级"], Badges());
        Assert.Equal(["大家晚上好"], Runs(block));
        block.DataContext = new ChatLine(new TimelineEntry(2, message), 19);
        Assert.Equal(["消费等级 36 级"], Badges());
        block.DataContext = new ChatLine(new TimelineEntry(3, message with { IsAnonymous = true }), 18);
        Assert.Empty(Badges());
        block.DataContext = Line(message with { UserId = 0, WealthLevel = 0 });
        Assert.Empty(Badges());
    });

    [Fact]
    public Task ActivityStartsWithHostAndRecycledScHeaderOnlyKeepsVisibleBadges() => host.RunAsync(() =>
    {
        LiveMessage message = new(MessageKind.Interaction, "小夏", "发放了红包", DateTimeOffset.UnixEpoch, UserId: 18)
        { Event = LiveEventKind.RedPacketStart, WealthLevel = 25 };
        MessageText block = new()
        { ShowWealthLevel = true, ShowNickname = false };
        void Show(LiveMessage item) => block.DataContext = new ChatLine(new TimelineEntry(1, item), 18);
        IEnumerable<string> Badges() => block.Inlines.OfType<InlineUIContainer>()
            .Where(container => container.Child is not TextBlock)
            .Select(container => AutomationProperties.GetName(container.Child));
        Show(message);
        Assert.Equal(["主播", "红包", "消费等级 25 级"], Badges());
        Show(message with { Event = LiveEventKind.LotteryAward, WealthLevel = 0 });
        Assert.Equal(["天选"], Badges());
        Show(message with { Kind = MessageKind.SuperChat, Event = null, UserId = 19 });
        Assert.Equal(["消费等级 25 级"], Badges());
        Assert.Equal(Visibility.Visible, block.Visibility);
        block.ShowWealthLevel = false;
        Assert.Equal(Visibility.Collapsed, block.Visibility);
        Show(message with { Kind = MessageKind.SuperChat, Event = null });
        Assert.Equal(["主播"], Badges());
        Assert.Equal(Visibility.Visible, block.Visibility);
    });

    [Fact]
    public Task MedalDetailsToggleIndependentlyIncludingAccessibleText() => host.RunAsync(() =>
    {
        LiveMessage message = new(MessageKind.Chat, "听众", "你好", DateTimeOffset.UtcNow)
        {
            Medal = new FanMedal("听歌", 12, 3, "https://i0.hdslb.com/guard.png")
        };
        MessageText block = new()
        { DataContext = Line(message), ShowNickname = false };
        MedalBadge Row(string description)
        {
            MedalBadge badge = Assert.IsType<MedalBadge>(Assert.Single(block.Inlines.OfType<InlineUIContainer>())
                .Child);
            Assert.Equal(description, badge.ToolTip);
            Assert.Equal(description, AutomationProperties.GetName(badge));
            Assert.Equal("听歌", badge.NameText);
            return badge;
        }
        Assert.Equal("12", Row("听歌 · 12 级 · 舰长").LevelText);
        block.ShowMedalLevel = false;
        Assert.IsType<EmoticonImage>(Row("听歌 · 舰长").Child);
        Assert.Null(Row("听歌 · 舰长").LevelText);
        block.ShowGuardIcon = false;
        Assert.Null(Row("听歌").Child);
        Assert.Empty(Row("听歌").GuardText);
        block.ShowMedalLevel = true;
        Assert.Equal("12", Row("听歌 · 12 级").LevelText);
        block.ShowMedals = false;
        Assert.Empty(block.Inlines.OfType<InlineUIContainer>());
        Assert.Equal(["你好"], Runs(block));
    });

    [Fact]
    public Task GiftArtworkUsesTheGiftSwitchAndIsRemovedWhenTheRowIsRecycled() => host.RunAsync(() =>
    {
        const string url = "https://s1.hdslb.com/bfs/live/flower.png";
        LiveMessage gift = new(MessageKind.Gift, "听众", "小花花", DateTimeOffset.UnixEpoch) { GiftIconUrl = url };
        MessageText block = new()
        { ShowEmoticons = false, DataContext = Line(gift) };
        EmoticonImage icon = Assert.IsType<EmoticonImage>(Assert.Single(block.Inlines.OfType<InlineUIContainer>())
            .Child);
        Assert.Equal(url, icon.Url);
        Assert.Equal("🎁", icon.Label);
        Assert.Equal(gift.Text, AutomationProperties.GetName(icon));
        Assert.Equal(["听众", " 送出 ", "小花花"], Runs(block));
        block.ShowGiftIcon = false;
        Assert.Empty(block.Inlines.OfType<InlineUIContainer>());
        Assert.Equal(["听众", " 送出 ", "小花花"], Runs(block));
        block.ShowGiftIcon = true;
        Assert.Single(block.Inlines.OfType<InlineUIContainer>());
        block.DataContext = Line(gift with { GiftIconUrl = null });
        Assert.Empty(block.Inlines.OfType<InlineUIContainer>());
        Assert.Equal("🎁 ", Runs(block).First());
    });

    [Fact]
    public Task HidingNicknameKeepsGiftNameWithoutAnOrphanVerb() => host.RunAsync(() =>
    {
        MessageText block = new()
        { DataContext = Line(new LiveMessage(MessageKind.Gift, "听众", "小花花", DateTimeOffset.UtcNow)) };
        Assert.Equal(["🎁 ", "听众", " 送出 ", "小花花"], Runs(block));
        block.ShowNickname = false;
        Assert.Equal(["🎁 ", "小花花"], Runs(block));
        block.ShowGiftIcon = false;
        Assert.Equal(["小花花"], Runs(block));
        block.ShowNickname = true;
        Assert.Equal(["听众", " 送出 ", "小花花"], Runs(block));
    });

    [Fact]
    public Task EmptySuperChatHeaderCollapsesAndReappearsWhenRecycled() => host.RunAsync(() =>
    {
        LiveMessage message = new(MessageKind.SuperChat, "听众", "晚上好", DateTimeOffset.UtcNow);
        MessageText block = new()
        { DataContext = Line(message), ShowNickname = false };
        Assert.Equal(Visibility.Collapsed, block.Visibility);
        Assert.Empty(block.Inlines);
        block.DataContext = Line(message with { Medal = new FanMedal("听歌", 12) });
        Assert.Equal(Visibility.Visible, block.Visibility);
        Assert.IsType<MedalBadge>(Assert.Single(block.Inlines.OfType<InlineUIContainer>()).Child);
        Assert.Empty(Runs(block));
        block.ShowMedals = false;
        Assert.Equal(Visibility.Collapsed, block.Visibility);
        block.ShowNickname = true;
        Assert.Equal(Visibility.Visible, block.Visibility);
        Assert.Equal(["听众"], Runs(block));
        block.ShowNickname = false;
        block.DataContext = Line(message with { Kind = MessageKind.Chat });
        Assert.Equal(Visibility.Visible, block.Visibility);
        Assert.Equal(["晚上好"], Runs(block));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task HiddenEmoticonsKeepShortcodesAndTranslationWithoutLeadingSpaces(bool bilingual) => host.RunAsync(() =>
    {
        ChatLine line = Line(new LiveMessage(MessageKind.Chat, "听众", "hello[花]", DateTimeOffset.UtcNow)
        {
            Emoticons = [new ChatEmoticon("[花]", "https://i0.hdslb.com/flower.png")]
        });
        MessageText block = new()
        { ShowNickname = false, ShowEmoticons = false, DataContext = line };
        Assert.Equal(["hello[花]"], Runs(block));
        Assert.Empty(block.Inlines.OfType<InlineUIContainer>());
        block.ShowEmoticons = true;
        Assert.IsType<EmoticonImage>(Assert.Single(block.Inlines.OfType<InlineUIContainer>()).Child);
        block.ShowEmoticons = false;
        line.SetTranslation("你好", bilingual);
        block.Translation = line.Translation;
        Assert.IsType<TranslationMark>(Assert.Single(block.Inlines.OfType<InlineUIContainer>()).Child);
        Assert.Equal(bilingual, block.Inlines.OfType<LineBreak>().Any());
        if (bilingual)
        {
            Assert.Equal(["hello[花]", "你好"], Runs(block));
        }
        else
        {
            Assert.Equal(["你好"], Runs(block));
            Assert.Equal("hello[花]", block.ToolTip);
        }
    });

    [Fact]
    public Task HiddenNamesStayHiddenInEmoticonRunsAndTranslationTooltips() => host.RunAsync(() =>
    {
        LiveMessage message = new(MessageKind.Chat, "模拟观众", "欢迎模拟观众[花]", DateTimeOffset.UnixEpoch)
        {
            TextWithoutNames = "欢迎[花]",
            Emoticons = [new ChatEmoticon("[花]", "https://i0.hdslb.com/bfs/live/flower.png")]
        };
        ChatLine line = new(new TimelineEntry(1, message));
        MessageText block = new() { ShowNickname = false, DataContext = line };

        Assert.Equal(["欢迎"], Runs(block));
        line.SetTranslation("Welcome");
        block.Translation = line.Translation;
        Assert.Equal("欢迎[花]", block.ToolTip);
        block.ShowNickname = true;
        Assert.Equal(message.Text, block.ToolTip);

        block.DataContext = null;
        Assert.Null(block.ToolTip);
        Assert.Empty(block.Inlines);
    });

    [Fact]
    public void MedalCssAlphaIsTheLastByte()
    {
        Assert.Equal(Color.FromArgb(0x99, 0xA7, 0x73, 0xF1), MedalBadge.ParseColor("#A773F199"));
        Assert.Equal(Color.FromRgb(0x11, 0x77, 0xFF), MedalBadge.ParseColor("#1177FF"));
        Assert.Null(MedalBadge.ParseColor("#12"));
        Assert.Null(MedalBadge.ParseColor("not a color"));
    }

    [Fact]
    public Task GuardIconPrecedesNameAndLevelInsideTheBadge() => host.RunAsync(() =>
    {
        const string url = "https://i0.hdslb.com/guard.png";
        MedalBadge badge = new(new FanMedal("晚间", 32, 3, url));
        EmoticonImage guard = Assert.IsType<EmoticonImage>(badge.Child);
        Assert.Equal(url, guard.Url);
        Assert.Equal("舰长", guard.Label);
        Assert.Equal("晚间", badge.NameText);
        Assert.Equal("32", badge.LevelText);
        MedalBadge fallback = new(new FanMedal("晚间", 32, 3));
        Assert.Null(fallback.Child);
        Assert.Equal("舰长", fallback.GuardText);
    });

    [Fact]
    public Task RepeatedImagesAndUnknownShortcodesRetainTheirOrderWhenRecycling() => host.RunAsync(() =>
    {
        LiveMessage message = new(MessageKind.Chat, "小海", "来[花][花]啦[微笑]", DateTimeOffset.Now)
        {
            Emoticons = [new ChatEmoticon("[花]", "https://i0.hdslb.com/flower.png")],
            Medal = new FanMedal("小花", 16, ColorStart: "#A773F199", ColorEnd: "#1177FF99")
        };
        MessageText block = new()
        { DataContext = Line(message) };
        Grid root = new()
        { Children = { block } };
        root.Measure(new Size(210, 110));
        root.Arrange(new Rect(0, 0, 210, 110));
        root.UpdateLayout();
        UIElement[] visuals = block.Inlines.OfType<InlineUIContainer>().Select(i => i.Child).ToArray();
        MedalBadge badge = Assert.IsType<MedalBadge>(visuals[0]);
        Assert.Equal("小花 · 16 级", badge.ToolTip);
        Assert.True(WindowDrag.CanStart(root, badge));
        Assert.Equal(4, visuals.Length);
        TextBlock name = Assert.IsType<TextBlock>(visuals[1]);
        Assert.Equal("小海", Assert.IsType<Run>(name.Inlines.FirstInline).Text);
        Assert.True(WindowDrag.CanStart(root, name));
        foreach (UIElement visual in visuals.Skip(2))
        {
            EmoticonImage image = Assert.IsType<EmoticonImage>(visual);
            Assert.Equal("[花]", image.Label);
            Assert.IsType<EmoticonPreview>(image.ToolTip);
            Assert.True(WindowDrag.CanStart(root, image));
        }
        Assert.Equal("啦[微笑]", Assert.IsType<Run>(block.Inlines.LastInline).Text);
        block.ShowMedals = false;
        Assert.Equal(2, block.Inlines.OfType<InlineUIContainer>().Count());
        block.DataContext = Line(new LiveMessage(MessageKind.Chat, "小鹿", "早安", DateTimeOffset.Now));
        Assert.Empty(block.Inlines.OfType<InlineUIContainer>());
        Assert.Equal("早安", Assert.IsType<Run>(block.Inlines.LastInline).Text);
        Assert.Equal("小鹿", Assert.IsType<Run>(block.Inlines.FirstInline).Text);
    });

    [Theory]
    [InlineData(MessageKind.Chat)]
    [InlineData(MessageKind.Gift)]
    [InlineData(MessageKind.SuperChat)]
    public Task MedalVisibilityCanChangeForExistingMessages(MessageKind kind) => host.RunAsync(() =>
    {
        MessageText block = new()
        {
            DataContext = Line(new LiveMessage(kind, "小鹿", "你好", DateTimeOffset.Now)
            {
                Medal = new FanMedal("晚间", 32, 3)
            })
        };
        Assert.IsType<MedalBadge>(Assert.IsType<InlineUIContainer>(block.Inlines.FirstInline).Child);
        block.ShowMedals = false;
        Assert.Empty(block.Inlines.OfType<InlineUIContainer>());
        block.ShowMedals = true;
        Assert.Single(block.Inlines.OfType<InlineUIContainer>(), inline => inline.Child is MedalBadge);
        Assert.Equal(kind == MessageKind.Chat ? 2 : 1, block.Inlines.OfType<InlineUIContainer>().Count());
    });

    [Fact]
    public Task TogglingTheSettingUpdatesTheRenderedList() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Chat, "听众", "早上好", DateTimeOffset.UtcNow)
        {
            Medal = new FanMedal("歌友", 42)
        });
        ChatView chat = new();
        chat.Attach(1, timeline);
        chat.Measure(new Size(336, 380));
        chat.Arrange(new Rect(0, 0, 336, 380));
        chat.UpdateLayout();
        ChatBody body = Assert.IsType<ChatBody>(VisualTreeProbe.Find<ChatBody>(chat.Feed));
        Assert.NotNull(VisualTreeProbe.Find<MedalBadge>(body));
        Assert.EndsWith("早上好", body.DrawnText);
        chat.Configure(new AppSettings { ShowMedals = false }, false);
        chat.UpdateLayout();
        Assert.False(body.Options?.ShowMedals);
        Assert.Null(VisualTreeProbe.Find<MedalBadge>(body));
        chat.Configure(new AppSettings(), false);
        chat.UpdateLayout();
        Assert.NotNull(VisualTreeProbe.Find<MedalBadge>(body));
        Assert.EndsWith("早上好", body.DrawnText);
    });
}
