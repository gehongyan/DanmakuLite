using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Tests.Themes;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Services.Images;
using DanmakuLite.Tests.Shared;

namespace DanmakuLite.Desktop.Tests.Controls.Images;

[Collection(nameof(UiCollection))]
public sealed class GiftPlaybackTests(UiHost ui)
{
    private const string Still = "https://i0.hdslb.com/test/still.png";
    private const string Moving = "https://i0.hdslb.com/test/moving.webp";

    [Fact]
    public Task StopsWhenClippedOrHiddenAndResumesFromCache() => ui.RunAsync(async () =>
    {
        int loads = 0;
        using ImageCache images = new(false, LoadStill, (_, token) =>
        {
            loads++;
            using MemoryStream input = GiftSamples.Open(true);
            return Task.FromResult(GiftDecoder.Decode(input, token));
        });
        EmojiImage icon = new(images, "礼物", Still, animation: Moving) { Height = 20, Width = 20 };
        ScrollViewer scroll = new()
        {
            Content = new StackPanel { Children = { icon, new Border { Height = 420 } } }
        };
        using ThemeHost host = new(scroll, 200, 100);
        Window window = host.Window;
        Image image = Assert.Single(icon.GetVisualDescendants().OfType<Image>());
        UiHost.Render(window, "ava-gift-still");
        Assert.Equal(0, loads);
        Assert.False(images.Animations.Running);
        Assert.NotNull(image.Source);
        var still = image.Source;
        Motion.Configure(window, AnimationMode.Always);
        UiHost.Render(window, "ava-gift-active");
        Assert.True(images.Animations.Running);
        Assert.NotNull(image.Source);
        Assert.NotSame(still, image.Source);
        var first = image.Source;
        for (int i = 0; i < 40 && first == image.Source; i++)
        {
            await Task.Delay(25);
        }
        Assert.NotSame(first, image.Source);
        scroll.Offset = new Vector(0, 190);
        UiHost.Render(window, "ava-gift-hidden");
        Assert.False(images.Animations.Running);
        scroll.Offset = default;
        UiHost.Render(window, "ava-gift-returned");
        Assert.True(images.Animations.Running);
        window.Hide();
        Assert.False(images.Animations.Running);
        window.Show();
        UiHost.Render(window, "ava-gift-reopened");
        Assert.True(images.Animations.Running);

        Motion.Configure(window, AnimationMode.Off);
        Assert.False(images.Animations.Running);
        Assert.Same(still, image.Source);
        Motion.Configure(window, AnimationMode.Always);
        Assert.True(images.Animations.Running);
        window.Content = null;
        Assert.False(images.Animations.Running);
        Assert.Equal(1, loads);
    });

    [Fact]
    public Task InlineGiftTracksTheCurrentRecycledMessageOnly() => ui.Run(() =>
    {
        using ImageCache images = new(false, LoadStill, (_, token) =>
        {
            using MemoryStream input = GiftSamples.Open(false);
            return Task.FromResult(GiftDecoder.Decode(input, token));
        });
        using ThemeHost host = new(new Border(), 320, 110);
        Window window = host.Window;
        Motion.Configure(window, AnimationMode.Always);
        ChatViewModel model = new();
        model.ApplyDisplay(new AppSettings { ShowGiftIcon = true }, false);
        RowHost rows = new(images, new DesktopActions(window, _ => { }), model, _ => { }, _ => { });
        LiveMessage message = new(MessageKind.Gift, "听众", "礼物", DateTimeOffset.UnixEpoch)
        {
            GiftIconUrl = Still,
            GiftAnimationUrl = Moving
        };
        MessageRow row = new(rows) { DataContext = new ChatLine(new TimelineEntry(1, message), SampleRoom.First) };
        window.Content = row;
        UiHost.Render(window, "ava-gift-line");
        Assert.True(images.Animations.Running);
        LiveMessage text = new(MessageKind.Chat, "听众", "普通文字", DateTimeOffset.UnixEpoch);
        row.DataContext = new ChatLine(new TimelineEntry(2, text), SampleRoom.First);
        UiHost.Render(window, "ava-gift-recycled");
        Assert.False(images.Animations.Running);
        row.DataContext = new ChatLine(new TimelineEntry(3, message), SampleRoom.First);
        UiHost.Render(window, "ava-gift-reused");
        Assert.True(images.Animations.Running);
        window.Content = null;
        Assert.False(images.Animations.Running);
    });

    private static Task<Bitmap?> LoadStill(Uri uri, int size, bool avatar, CancellationToken token) =>
        Task.FromResult<Bitmap?>(new WriteableBitmap(new PixelSize(4, 4), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul));
}
