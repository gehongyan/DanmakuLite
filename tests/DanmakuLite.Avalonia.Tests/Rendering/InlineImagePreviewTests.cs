using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Tests.Themes;
using DanmakuLite.Desktop.Views.Composer;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class InlineImagePreviewTests(UiHost ui)
{
    private const string First = "https://i0.hdslb.com/test/first.png";
    private const string Second = "https://i0.hdslb.com/test/second.png";

    [Fact]
    public Task InlinePreviewSwitchesImmediatelyAndIgnoresLateImagesAfterRecycling() => ui.RunAsync(async () =>
    {
        List<string> requests = [];
        CancellationToken firstToken = default;
        TaskCompletionSource<Bitmap?> delayed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ImageCache images = new(false, (uri, size, _, token) =>
        {
            if (size == ImageCacheLimits.PreviewSize)
            {
                requests.Add(uri.AbsoluteUri);
                if (uri.AbsoluteUri == First)
                {
                    firstToken = token;
                    return delayed.Task;
                }
            }
            return Task.FromResult<Bitmap?>(Image(size));
        });
        using ThemeHost host = new(new Border(), 390, 340);
        Window window = host.Window;
        ChatViewModel model = new();
        model.ApplyDisplay(new AppSettings { ShowNickname = false, ShowTime = false }, false);
        RowHost rows = new(images, new DesktopActions(window, _ => { }), model, _ => { }, _ => { });
        LiveMessage message = new(MessageKind.Chat, "听众", "[甲][乙]普通文字", DateTimeOffset.UnixEpoch)
        {
            Emoticons = [new ChatEmoticon("[甲]", First), new ChatEmoticon("[乙]", Second)]
        };
        MessageRow row = new(rows)
        {
            DataContext = new ChatLine(new TimelineEntry(1, message), SampleRoom.First),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom
        };
        window.Content = row;
        UiHost.Render(window, "hover-before");
        Point at = row.TranslatePoint(new Point(12, row.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        Assert.True(row.IsPointerOver);
        Assert.Empty(requests);
        await WaitForPreview(window, () => requests.Count > 0);
        Assert.Equal([First], requests);
        window.MouseMove(at + new Vector(25, 0));
        Assert.Equal([First, Second], requests);
        Assert.True(firstToken.IsCancellationRequested);
        delayed.SetResult(Image(320));
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        UiHost.Render(window, "hover-second");
        ToolTip current = Assert.Single(window.GetVisualDescendants().OfType<ToolTip>());
        Assert.Equal("[乙]", Assert.Single(current.GetVisualDescendants().OfType<TextBlock>()).Text);
        var image = Assert.Single(current.GetVisualDescendants().OfType<Avalonia.Controls.Image>());
        Assert.Equal(160, image.Bounds.Width);
        Assert.Equal(160, image.Bounds.Height);
        row.DataContext = null;
        window.UpdateLayout();
        Assert.Empty(window.GetVisualDescendants().OfType<ToolTip>());
    });

    [Fact]
    public Task ConsecutiveRowsShareTheDelayAndMovingRowsCloseThePreview() => ui.RunAsync(async () =>
    {
        using ImageCache images = new(false, (_, size, _, _) => Task.FromResult<Bitmap?>(Image(size)));
        using ThemeHost host = new(new Border(), 390, 340);
        Window window = host.Window;
        ChatViewModel model = new();
        model.ApplyDisplay(new AppSettings { ShowNickname = false, ShowTime = false }, false);
        RowHost rows = new(images, new DesktopActions(window, _ => { }), model, _ => { }, _ => { });
        MessageRow CreateRow(int id, string url)
        {
            LiveMessage message = new(MessageKind.Chat, "听众", "[甲]", DateTimeOffset.UnixEpoch)
            {
                Emoticons = [new ChatEmoticon("[甲]", url)]
            };
            return new MessageRow(rows)
            {
                DataContext = new ChatLine(new TimelineEntry(id, message), SampleRoom.First)
            };
        }
        MessageRow first = CreateRow(1, First);
        MessageRow second = CreateRow(2, Second);
        StackPanel stack = new() { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom };
        stack.Children.Add(first);
        stack.Children.Add(second);
        window.Content = stack;
        UiHost.Render(window, "hover-rows");
        Point At(MessageRow row) => row.TranslatePoint(new Point(12, row.Bounds.Height / 2), window)!.Value;
        window.MouseMove(At(first));
        await WaitForPreview(window, () => ToolTip.GetIsOpen(first));
        window.MouseMove(At(first) + new Vector(1, 0));
        window.MouseMove(At(second));
        Assert.False(ToolTip.GetIsOpen(first));
        Assert.True(ToolTip.GetIsOpen(second));
        second.Margin = new Thickness(12, 0, 0, 0);
        window.UpdateLayout();
        Assert.False(ToolTip.GetIsOpen(second));
        Assert.Null(ToolTip.GetTip(second));
    });

    [Fact]
    public Task PickerOnlyLoadsLargeImagesOnHoverAndSwitchesWithoutAnotherDelay() => ui.RunAsync(async () =>
    {
        List<string> requests = [];
        using ImageCache images = new(false, (uri, size, _, _) =>
        {
            if (size == ImageCacheLimits.PreviewSize)
            {
                requests.Add(uri.AbsoluteUri);
            }
            return Task.FromResult<Bitmap?>(Image(size));
        });
        EmojiCatalog catalog = new(images);
        using ThemeHost host = new(catalog, 340, 560);
        catalog.ShowItems([new LiveEmoticon("通用", "第一张", "a", First),
            new LiveEmoticon("通用", "第二张", "b", Second)]);
        host.Window.UpdateLayout();
        Button[] buttons = catalog.GetVisualDescendants().OfType<Button>()
            .Where(button => button.IsEffectivelyVisible && button.Classes.Contains("emote")).ToArray();
        Assert.Equal(2, buttons.Length);
        host.Hover(buttons[0]);
        Assert.Empty(requests);
        await WaitForPreview(host.Window, () => requests.Count > 0);
        Assert.Equal([First], requests);
        host.Hover(buttons[1]);
        Assert.Equal([First, Second], requests);
        Assert.False(ToolTip.GetIsOpen(buttons[0]));
        Assert.True(ToolTip.GetIsOpen(buttons[1]));
        host.Window.MouseMove(new Point(0, 0));
        Assert.False(ToolTip.GetIsOpen(buttons[1]));
    });

    private static async Task WaitForPreview(Window window, Func<bool> ready)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(4));
        while (!ready())
        {
            await Task.Delay(20, timeout.Token);
            window.UpdateLayout();
        }
    }

    private static Bitmap Image(int size) => new WriteableBitmap(
        new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
}
