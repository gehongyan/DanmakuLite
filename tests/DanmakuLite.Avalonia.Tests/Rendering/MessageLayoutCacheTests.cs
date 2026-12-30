using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Rendering;
using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessageLayoutCacheTests(UiHost ui)
{
    [Fact]
    public Task RecyclingIsBoundedAndNeverSharesAnActiveDocument() => ui.Run(() =>
    {
        using ImageCache images = new(true);
        FeedTypography font = new(new ChatViewModel(), Palette.Current);
        MessageLayoutCache cache = new();
        List<ChatLine> lines = [];
        for (int index = 0; index <= MessageLayoutCache.Capacity; index++)
        {
            ChatLine line = new(new TimelineEntry(index, SampleMessages.At(index)));
            lines.Add(line);
            MessageDocument item = new(line, font, images, () => { });
            item.Measure(245);
            cache.Return(item);
        }
        Assert.Equal(MessageLayoutCache.Capacity, cache.Count);
        Assert.Null(cache.Take(lines[0], static () => { }));
        using MessageDocument? last = cache.Take(lines[^1], static () => { });
        Assert.NotNull(last);
        Assert.Null(cache.Take(lines[^1], static () => { }));
        Assert.True(last.Measure(205) > 0);
        cache.Clear();
        Assert.Equal(0, cache.Count);
    });

    [Fact]
    public Task SharedMedalsRetireWithTheFinalDocument() => ui.Run(() =>
    {
        using ImageCache images = new(true);
        FeedTypography font = new(new ChatViewModel { ShowMedals = true, ShowMedalLevel = true }, Palette.Current);
        MessageLayoutCache recent = new();
        ChatLine first = new(new TimelineEntry(1, SampleMessages.At(2)));
        ChatLine second = new(new TimelineEntry(2, SampleMessages.At(14)));
        MessageDocument a = new(first, font, images, () => { });
        MessageDocument b = new(second, font, images, () => { });
        a.Measure(155);
        b.Measure(295);
        Assert.Equal(2, font.LabelCount);
        recent.Return(a);
        b.Dispose();
        Assert.Equal(2, font.LabelCount);
        recent.Clear();
        Assert.Equal(0, font.LabelCount);
    });

    [Fact]
    public Task ReusedWealthImageOnlyRepaintsTheCurrentOwner() => ui.RunAsync(async () =>
    {
        List<Uri> requests = [];
        List<CancellationToken> tokens = [];
        List<TaskCompletionSource<Bitmap?>> loads = [];
        using ImageCache images = new(false, (uri, _, _, token) =>
        {
            requests.Add(uri);
            tokens.Add(token);
            TaskCompletionSource<Bitmap?> source = new();
            loads.Add(source);
            return source.Task;
        });
        FeedTypography font = new(new ChatViewModel { ShowWealthLevel = true }, Palette.Current);
        MessageLayoutCache cache = new();
        LiveMessage chat = new(MessageKind.Chat, "晴天", "晚上好", DateTimeOffset.UnixEpoch) { WealthLevel = 46 };
        ChatLine line = new(new TimelineEntry(1, chat));
        int oldPaints = 0;
        int newPaints = 0;
        MessageDocument original = new(line, font, images, () => oldPaints++);
        double height = original.Measure(162);
        Assert.Equal(WealthMedalCatalog.Url(46), Assert.Single(requests).AbsoluteUri);
        cache.Return(original);
        Assert.True(tokens[0].IsCancellationRequested);

        using MessageDocument? next = cache.Take(line, () => newPaints++);
        Assert.NotNull(next);
        Assert.Same(original, next);
        Assert.Equal(2, loads.Count);
        Assert.Equal(requests[0], requests[1]);
        loads[0].SetResult(Icon());
        loads[1].SetResult(Icon());
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.Equal(0, oldPaints);
        Assert.Equal(1, newPaints);
        Assert.Equal(height, next.Measure(162));
        using MessageDocument other = new(new ChatLine(new TimelineEntry(2, chat)), font, images, () => { });
        Assert.Equal(2, requests.Count);

        static Bitmap Icon() => new WriteableBitmap(
            new PixelSize(108, 48), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
    });

    [Fact]
    public Task UnknownHiddenAndAnonymousLevelsNeverRequestAnImage() => ui.Run(() =>
    {
        int requests = 0;
        using ImageCache images = new(false, (_, _, _, _) =>
        {
            requests++;
            return Task.FromResult<Bitmap?>(null);
        });
        ChatViewModel display = new() { ShowWealthLevel = true };
        FeedTypography font = new(display, Palette.Current);
        LiveMessage chat = new(MessageKind.Chat, "晴天", "晚上好", DateTimeOffset.UnixEpoch);
        Check(chat);
        Check(chat with { WealthLevel = 999 });
        Check(chat with { WealthLevel = 44, IsAnonymous = true });
        display.ShowWealthLevel = false;
        Check(chat with { WealthLevel = 44 });
        Assert.Equal(0, requests);
        Assert.Equal(0, font.LabelCount);

        void Check(LiveMessage message)
        {
            ChatLine line = new(new TimelineEntry(1, message));
            using MessageDocument document = new(line, font, images, static () => { });
            Assert.InRange(document.Measure(98), 10, 120);
        }
    });

    [Fact]
    public Task LongTextImagesAndTranslationsCannotBeReused() => ui.Run(() =>
    {
        using ImageCache images = new(true);
        FeedTypography font = new(new ChatViewModel(), Palette.Current);
        MessageLayoutCache cache = new();
        LiveMessage chat = SampleMessages.At(0);
        Check(chat with { Text = new string('字', 513) });
        Check(chat with { Emoticons = [new ChatEmoticon("表情", "https://example.invalid/image.png")] });
        Check(SampleMessages.At(7) with { GiftIconUrl = "https://example.invalid/gift.png" });
        ChatLine changed = new(new TimelineEntry(2, chat));
        cache.Return(new MessageDocument(changed, font, images, () => { }));
        changed.SetTranslation("译文");
        Assert.Null(cache.Take(changed, static () => { }));
        Assert.Equal(0, cache.Count);
        cache.Return(new MessageDocument(changed, font, images, () => { }));
        Assert.Equal(0, cache.Count);

        void Check(LiveMessage message)
        {
            ChatLine line = new(new TimelineEntry(1, message));
            cache.Return(new MessageDocument(line, font, images, () => { }));
            Assert.Null(cache.Take(line, static () => { }));
        }
    });
}
