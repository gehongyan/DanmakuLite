using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Rendering;
using DanmakuLite.Presentation;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class ChatDecorationTests(UiHost ui)
{
    private static readonly LiveMessage Chat = new(MessageKind.Chat, "小舟", "晚安", DateTimeOffset.UnixEpoch,
        UserId: 15)
    {
        WealthLevel = 56,
        Medal = new FanMedal("星海", 27),
        Decoration = new ChatDecoration(true, "title-1275-1", 175)
    };

    [Fact]
    public Task ALineCanEndAfterAnyBadgeAndWidthChangesRestoreTheName() => ui.Run(() =>
    {
        using ImageCache images = new(true);
        ChatViewModel display = new();
        display.ApplyDisplay(new AppSettings { FontSize = 15 }, false);
        FeedTypography font = new(display, Palette.Current);
        ChatLine line = new(new TimelineEntry(1, Chat));
        ChatTitle title = Assert.IsType<ChatTitle>(line.Title);
        using MessageParagraph paragraph = MessageContent.Compose(line, font, images, static () => { },
            new WealthRun(56, font, images, static () => { }), new TitleRun(title, font, images, static () => { }));
        Assert.IsType<WealthRun>(paragraph.GetTextRun(0));
        Assert.IsType<BadgeRun>(paragraph.GetTextRun(1));
        Assert.IsType<BadgeRun>(paragraph.GetTextRun(2));
        Assert.IsType<TitleRun>(paragraph.GetTextRun(3));
        double sum = 0;
        for (int index = 0; index < 4; index++)
        {
            sum += Assert.IsAssignableFrom<DrawableTextRun>(paragraph.GetTextRun(index)).Size.Width;
            if (index == 0)
            {
                continue;
            }

            using TextLayout layout = Layout(sum - 4);
            Assert.Equal(index, layout.TextLines[0].TextRuns.OfType<DrawableTextRun>().Count());
            Assert.IsAssignableFrom<DrawableTextRun>(layout.TextLines[1].TextRuns[0]);
        }

        using TextLayout narrow = Layout(sum + 18);
        Assert.Equal(4, narrow.TextLines[0].TextRuns.OfType<DrawableTextRun>().Count());
        Assert.Equal(5, narrow.TextLines[1].FirstTextSourceIndex);
        Assert.Equal(Chat.Nickname, Assert.IsType<TextCharacters>(paragraph.GetTextRun(5)).Text.ToString());
        using TextLayout wide = Layout(460);
        Assert.Single(wide.TextLines);
        Assert.Equal(Chat.Nickname, Assert.IsType<TextCharacters>(paragraph.GetTextRun(4)).Text.ToString());

        TextLayout Layout(double width)
        {
            paragraph.Measure(width);
            GenericTextParagraphProperties properties = new(font.Body, textWrapping: TextWrapping.Wrap);
            TextLayout result = new(paragraph, properties, maxWidth: width);
            Assert.Equal(result.Height, paragraph.Height, 3);
            return result;
        }
    });

    [Fact]
    public Task RecyclingDropsImageSubscriptionsAndSwitchesRemainIndependent() => ui.Run(() =>
    {
        List<(Uri Uri, int Size, CancellationToken Token)> requests = [];
        using ImageCache images = new(false, (uri, size, _, token) =>
        {
            requests.Add((uri, size, token));
            TaskCompletionSource<Bitmap?> load = new(TaskCreationOptions.RunContinuationsAsynchronously);
            token.Register(() => load.TrySetResult(null));
            return load.Task;
        });
        ChatViewModel model = new() { ShowWealthLevel = false, ShowMedals = false, ShowNickname = false };
        FeedTypography font = new(model, Palette.Current);
        MessageLayoutCache cache = new();
        ChatLine line = new(new TimelineEntry(1, Chat));
        MessageDocument first = new(line, font, images, static () => { });
        double height = first.Measure(172);
        Assert.Equal(2, requests.Count);
        Assert.All(requests, item => Assert.Equal(ImageCacheLimits.PreviewSize, item.Size));
        Assert.Contains(requests, item => item.Uri.AbsoluteUri == ChatArt.Bubble(175));
        Assert.Contains(requests, item => item.Uri.AbsoluteUri == line.Title?.ImageUrl);
        cache.Return(first);
        Assert.All(requests, item => Assert.True(item.Token.IsCancellationRequested));
        using (MessageDocument? second = cache.Take(line, static () => { }))
        {
            Assert.NotNull(second);
            Assert.Same(first, second);
            Assert.Equal(height, second.Measure(172));
            Assert.Equal(4, requests.Count);
        }

        model.ShowUserTitle = false;
        Check(Chat, ChatArt.Bubble(175));
        model.ShowChatBubble = false;
        Check(Chat, null);
        model.ShowUserTitle = true;
        Check(Chat, line.Title?.ImageUrl);
        model.ShowChatBubble = true;
        Check(Chat with { IsAnonymous = true }, null);
        Check(Chat with { Decoration = new ChatDecoration(true, "title-999999-1", int.MaxValue) }, null);

        void Check(LiveMessage message, string? expected)
        {
            requests.Clear();
            ChatLine current = new(new TimelineEntry(2, message));
            using MessageDocument document = new(current, font, images, static () => { });
            Assert.True(document.Measure(180) > 0);
            if (expected == null)
            {
                Assert.Empty(requests);
            }
            else
            {
                Assert.Equal(expected, Assert.Single(requests).Uri.AbsoluteUri);
            }
        }
    });

    [Fact]
    public Task RepeatedResizingMatchesFreshLayoutWithALongNameAndEmotes() => ui.Run(() =>
    {
        using ImageCache images = new(true);
        ChatViewModel model = new();
        model.ApplyDisplay(new AppSettings { ShowTime = true, FontSize = 16 }, false);
        FeedTypography font = new(model, Palette.Current);
        LiveMessage message = Chat with
        {
            Nickname = string.Concat(Enumerable.Repeat("长昵称Studio", 8)),
            Text = "[笑]",
            Emoticons = [new ChatEmoticon("[笑]", "offline:smile")]
        };
        ChatLine line = new(new TimelineEntry(1, message));
        using MessageDocument cached = new(line, font, images, static () => { });
        double wide = cached.Measure(780);
        Assert.True(cached.Measure(162) > wide);
        for (int step = 0; step <= 90; step++)
        {
            double width = 126 + Math.Abs(step - 45) * 6.5;
            using MessageDocument fresh = new(line, font, images, static () => { });
            Assert.Equal(fresh.Measure(width), cached.Measure(width));
        }
        Assert.Equal(wide, cached.Measure(780));
    });
}
