using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Tests.Views;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class ChatBodyTests(WpfTestHost host)
{
    private static readonly LiveMessage Chat = new(MessageKind.Chat, "听众", "晚上好", DateTimeOffset.UnixEpoch)
    {
        WealthLevel = 19,
        Medal = new FanMedal("晚风", 12),
        TextWithoutNames = "隐藏后的正文"
    };

    private static ChatLine Line(LiveMessage message) => new(new TimelineEntry(1, message));

    private static ChatBody Create(ChatLine line, ChatViewModel? options = null)
    {
        ChatBody body = new()
        {
            Options = options ?? new ChatViewModel { ShowWealthLevel = true },
            DataContext = line,
            NicknameBrush = Brushes.CornflowerBlue
        };
        TextElement.SetFontSize(body, 14);
        TextElement.SetForeground(body, Brushes.White);
        return body;
    }

    private static byte[] Render(FrameworkElement body, int width = 290)
    {
        const int height = 140;
        body.Measure(new Size(width, double.PositiveInfinity));
        body.Arrange(new Rect(0, 0, width, body.DesiredSize.Height));
        body.UpdateLayout();
        RenderTargetBitmap image = new(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(body);
        byte[] pixels = new byte[width * height * 4];
        image.CopyPixels(pixels, width * 4, 0);
        return pixels;
    }

    [Fact]
    public Task DrawnNicknameWrapsAtTheOriginalSizeAndSurvivesRecycling() => host.RunAsync(() =>
    {
        const string nickname = "CloudsOverTheEndlessSummerSky1234567890";
        ChatBody body = Create(Line(Chat with { Nickname = nickname }));
        Render(body, 158);
        Assert.Equal(nickname + "\u00a0\u00a0" + Chat.Text, body.DrawnText);
        double tall = body.ActualHeight;
        Render(body, 740);
        Assert.True(body.ActualHeight < tall);
        body.DataContext = Line(Chat with { Nickname = "夏" });
        Render(body, 158);
        Assert.Equal("夏\u00a0\u00a0" + Chat.Text, body.DrawnText);
        Assert.True(body.ActualHeight < tall);
    });

    [Fact]
    public Task RecyclingKeepsTheSamePixelsAsANewRow() => host.RunAsync(() =>
    {
        ChatBody reused = Create(Line(Chat));
        LiveMessage[] changes =
        [
            Chat,
            Chat with { Nickname = "乙", Text = "下一条消息，包含 emoji 🎵，长内容在这里自动换行。", WealthLevel = 9 },
            Chat with { Medal = new FanMedal("晴天", 38, 3, ColorStart: "#44557799", ColorEnd: "#AACCFFDD") },
            Chat with { Text = "空白\n下一行" },
            Chat with { Medal = null, WealthLevel = 0 },
            Chat with { Event = LiveEventKind.Mirror },
            Chat
        ];
        foreach (LiveMessage message in changes)
        {
            ChatLine line = Line(message);
            reused.DataContext = line;
            byte[] expected = Render(Create(line));
            Assert.Contains(expected, b => b > 0);
            Assert.True(expected.AsSpan().SequenceEqual(Render(reused)), $"复用后内容不一致 {message.Text}");
        }
        reused.DataContext = null;
        Assert.DoesNotContain(Render(reused), b => b != 0);
        Assert.Empty(reused.Children.Cast<UIElement>());
    });

    [Fact]
    public Task HiddenNamesAndAppearanceChangesInvalidateTheDrawing() => host.RunAsync(() =>
    {
        ChatViewModel options = new() { ShowWealthLevel = true };
        ChatBody body = Create(Line(Chat), options);
        byte[] first = Render(body);
        Assert.StartsWith("听众", body.DrawnText);
        double height = body.DesiredSize.Height;
        body.NicknameBrush = Brushes.Yellow;
        Assert.False(first.AsSpan().SequenceEqual(Render(body)));
        options.ShowNickname = false;
        options.ShowMedals = options.ShowWealthLevel = false;
        byte[] anonymous = Render(body);
        Assert.Equal("隐藏后的正文", body.DrawnText);
        Assert.Empty(body.Children.Cast<UIElement>());
        TextElement.SetForeground(body, Brushes.Coral);
        Assert.False(anonymous.AsSpan().SequenceEqual(Render(body)));
        TextElement.SetFontSize(body, 24);
        Render(body);
        Assert.True(body.DesiredSize.Height > height);
    });

    [Fact]
    public Task BadgeIndentOnlyAppliesToFirstLineAndNarrowRowsRecover() => host.RunAsync(() =>
    {
        ChatBody body = Create(Line(Chat with { Text = new string('晚', 42) }));
        Render(body, 220);
        Assert.InRange(body.DesiredSize.Height, 55, 95);
        Assert.NotNull(body.DrawnText);
        Render(body, 64);
        Assert.NotNull(VisualTreeProbe.Find<MessageText>(body));
        Assert.Null(body.DrawnText);
        Render(body, 300);
        Assert.Null(VisualTreeProbe.Find<MessageText>(body));
        Assert.NotNull(body.DrawnText);
        Assert.NotNull(VisualTreeProbe.Find<MedalBadge>(body));
    });

    [Theory]
    [InlineData(330, "小舟")]
    [InlineData(161, "模拟昵称需要反复换行")]
    [InlineData(118, "小舟")]
    public Task SingleStickerKeepsItsOwnColumnBesideTheCompleteSender(int width, string name) =>
        host.RunAsync(() =>
        {
            LiveMessage message = Chat with
            {
                Text = "[花]",
                Nickname = name,
                TextWithoutNames = null,
                Emoticons = [new ChatEmoticon("[花]", "https://i0.hdslb.com/flower.png")]
            };
            ChatBody body = Create(Line(message));
            Render(body, width);
            MessageText sender = Assert.Single(body.Children.OfType<MessageText>());
            Assert.True(sender.SenderOnly);
            EmoticonImage sticker = Assert.Single(body.Children.OfType<EmoticonImage>());
            Assert.IsType<EmoticonPreview>(sticker.ToolTip);
            Point image = sticker.TranslatePoint(default, body);
            Point left = sender.TranslatePoint(default, body);
            Assert.InRange(image.X - left.X - sender.ActualWidth, 5, 7);
            Assert.InRange(image.X + sticker.ActualWidth, 32, width + 1);
            Assert.InRange(Math.Abs(image.Y + sticker.ActualHeight / 2
                - left.Y - sender.ActualHeight / 2), 0, 1);
            Assert.Equal(width < 180, sender.ActualHeight > 30);
            Assert.DoesNotContain(sender.Inlines.OfType<InlineUIContainer>(), x => x.Child is EmoticonImage);

            body.DataContext = Line(message with { Text = "[花]混排" });
            Render(body, width);
            Assert.Empty(body.Children.OfType<EmoticonImage>());
            Assert.NotNull(VisualTreeProbe.Find<EmoticonImage>(body));
            body.DataContext = Line(message);
            Render(body, width);
            Assert.Single(body.Children.OfType<EmoticonImage>());
        });

    [Fact]
    public Task RichContentUsesTheOriginalControlsWithoutHidingText() => host.RunAsync(() =>
    {
        ChatLine line = new(new TimelineEntry(1, Chat with { UserId = 24 }), 24);
        ChatBody body = Create(line);
        Render(body);
        Assert.NotNull(VisualTreeProbe.Find<MessageText>(body));
        body.DataContext = Line(Chat with
        {
            Text = "[花]",
            Emoticons = [new ChatEmoticon("[花]", "https://i0.hdslb.com/flower.png")]
        });
        Render(body);
        Assert.NotNull(VisualTreeProbe.Find<EmoticonImage>(body));
        Assert.Null(body.DrawnText);
        ChatViewModel options = Assert.IsType<ChatViewModel>(body.Options);
        options.ShowEmoticons = false;
        Render(body);
        Assert.EndsWith("[花]", body.DrawnText);
        Assert.Null(VisualTreeProbe.Find<EmoticonImage>(body));
    });
}
