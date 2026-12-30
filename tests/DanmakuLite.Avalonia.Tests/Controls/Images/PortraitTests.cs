using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Tests.Themes;

namespace DanmakuLite.Desktop.Tests.Controls.Images;

[Collection(nameof(UiCollection))]
public sealed class PortraitTests(UiHost ui)
{
    private const string Original = "https://i2.hdslb.com/bfs/face/synthetic.jpg";
    private const string Thumbnail = Original + "@96w_96h_1c.jpg";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task HeaderAndRoomCardsShareOneThumbnailOrFallback(bool supported) => ui.Run(() =>
    {
        List<string> requests = [];
        using ImageCache cache = new(false, (uri, size, avatar, _) =>
        {
            Assert.True(avatar);
            Assert.Equal(96, size);
            requests.Add(uri.AbsoluteUri);
            return Task.FromResult(!supported && uri.AbsoluteUri == Thumbnail ? null : Create());
        });
        Portrait header = new(cache, 32);
        Portrait card = new(cache, 40);
        header.Set("模拟主播", Original);
        card.Set("模拟主播", Original);
        using ThemeHost host = new(new StackPanel { Children = { header, card } });

        Image first = Assert.Single(header.GetVisualDescendants().OfType<Image>());
        Image second = Assert.Single(card.GetVisualDescendants().OfType<Image>());
        Assert.NotNull(first.Source);
        Assert.Same(first.Source, second.Source);
        Assert.False(Assert.Single(header.GetVisualDescendants().OfType<TextBlock>()).IsVisible);
        Assert.Equal(supported ? [Thumbnail] : new[] { Thumbnail, Original }, requests);
    });

    [Fact]
    public Task AvatarCropCannotReplaceAnOriginalUsedByOtherControls() => ui.Run(() =>
    {
        List<string> requests = [];
        using ImageCache cache = new(false, (uri, _, _, _) =>
        {
            requests.Add(uri.AbsoluteUri);
            return Task.FromResult<Bitmap?>(Create());
        });
        using ImageHandle? plain = cache.Acquire(Original, static () => { });
        using ImageHandle? avatar = cache.Acquire(Original, static () => { }, avatar: true);
        using ImageHandle? preview = cache.Acquire(Original, static () => { }, preview: true, avatar: true);
        using ImageHandle? preSized = cache.Acquire(Thumbnail, static () => { }, avatar: true);
        Assert.NotNull(plain?.Bitmap);
        Assert.NotNull(avatar?.Bitmap);
        Assert.NotSame(plain.Bitmap, avatar.Bitmap);
        Assert.NotNull(preview?.Bitmap);
        Assert.NotNull(preSized?.Bitmap);
        Assert.Equal([Original, Thumbnail, Original, Thumbnail], requests);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ClearingOrSwitchingRoomsDuringCropNeverDownloadsTheStaleOriginal(bool clear) => ui.RunAsync(async () =>
    {
        const string other = "https://i0.hdslb.com/bfs/face/next.png";
        TaskCompletionSource<Bitmap?> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> requests = [];
        CancellationToken shared = default;
        using ImageCache cache = new(false, (uri, _, _, token) =>
        {
            requests.Add(uri.AbsoluteUri);
            if (requests.Count == 1)
            {
                shared = token;
                return pending.Task;
            }
            return Task.FromResult<Bitmap?>(Create());
        });
        Portrait portrait = new(cache, 32);
        portrait.Set("模拟主播", Original);
        using ThemeHost host = new(portrait);
        Assert.Equal(Thumbnail, Assert.Single(requests));
        if (clear)
        {
            cache.Clear();
        }
        else
        {
            portrait.Set("下一位", other);
        }
        Assert.True(shared.IsCancellationRequested);
        pending.SetResult(null);
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        Assert.Equal(clear ? [Thumbnail] : new[] { Thumbnail, other + "@96w_96h_1c.png" }, requests);
        Image view = Assert.Single(portrait.GetVisualDescendants().OfType<Image>());
        Assert.Equal(!clear, view.Source != null);
    });

    private static Bitmap Create() =>
        new WriteableBitmap(new PixelSize(96, 96), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
}
