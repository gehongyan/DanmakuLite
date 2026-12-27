using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Rendering;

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
        Assert.Null(cache.Take(lines[0]));
        using MessageDocument? last = cache.Take(lines[^1]);
        Assert.NotNull(last);
        Assert.Null(cache.Take(lines[^1]));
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
        Assert.Null(cache.Take(changed));
        Assert.Equal(0, cache.Count);
        cache.Return(new MessageDocument(changed, font, images, () => { }));
        Assert.Equal(0, cache.Count);

        void Check(LiveMessage message)
        {
            ChatLine line = new(new TimelineEntry(1, message));
            cache.Return(new MessageDocument(line, font, images, () => { }));
            Assert.Null(cache.Take(line));
        }
    });
}
