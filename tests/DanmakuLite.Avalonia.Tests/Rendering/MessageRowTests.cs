using System.Runtime.InteropServices;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Rendering;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Tests.Themes;
using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessageRowTests(UiHost ui)
{
    [Theory]
    [InlineData(12, true)]
    [InlineData(12, false)]
    [InlineData(14, false)]
    [InlineData(19, false)]
    public Task GiftAmountIsCenteredWithTheSender(int size, bool compact) => ui.Run(() =>
    {
        const int width = 440;
        using ThemeHost host = new(new Border(), width, 80);
        using ImageCache images = new(true);
        ChatViewModel model = new();
        model.ApplyDisplay(new AppSettings { FontSize = size, ShowTime = false }, compact);
        RowHost rows = new(images, new DesktopActions(host.Window, _ => { }), model, _ => { }, _ => { });
        LiveMessage gift = new(MessageKind.Gift, "星光", "盛典门票", DateTimeOffset.UnixEpoch,
            Count: 1, Price: 0.1m)
        { Medal = new FanMedal("听歌", 11), GiftIconUrl = "offline:gift" };
        MessageRow row = new(rows) { DataContext = new ChatLine(new TimelineEntry(1, gift), SampleRoom.First) };
        host.Window.Content = new StackPanel { Children = { row } };
        UiHost.Render(host.Window, $"gift-{size}-{compact}");
        using var frame = host.Window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using var buffer = frame.Lock();
        Assert.Equal(width, buffer.Size.Width);
        Assert.True(buffer.RowBytes >= width * 4 && buffer.Size.Height >= row.Bounds.Height);
        // 右侧数值用白色和薄荷色。取有亮色字形的像素行，允许字体上下留白带来的偏差。
        List<int> ink = [];
        byte[] pixels = new byte[112 * 4];
        for (int y = 0; y < row.Bounds.Height; y++)
        {
            Marshal.Copy(buffer.Address + y * buffer.RowBytes + (width - 112) * 4, pixels, 0, pixels.Length);
            if (Enumerable.Range(0, 112).Any(x => pixels[x * 4 + 1] > 160))
            {
                ink.Add(y);
            }
        }
        Assert.NotEmpty(ink);
        double center = (ink[0] + ink[^1] + 1) / 2d;
        Assert.InRange(center - row.Bounds.Height / 2, -1.5, 1.5);
    });

    [Theory]
    [InlineData(true, true, 2)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    public Task HoverOverlaysButtonsWithoutRewrappingBody(bool manual, bool pins, int count) => ui.Run(() =>
    {
        StackPanel list = new() { Margin = new Thickness(10) };
        using ThemeHost host = new(list, 256, 300);
        using ImageCache images = new(true);
        Motion.Configure(host.Window, AnimationMode.Off);
        ChatViewModel model = new();
        model.ApplyDisplay(new AppSettings { ShowTime = true, ShowMessagePins = pins, FontSize = 15 }, false);
        RowHost rows = new(images, new DesktopActions(host.Window, _ => { }), model, _ => { }, _ => { });
        LiveMessage chat = new(MessageKind.Chat, "星光", new string('晚', 42), DateTimeOffset.UnixEpoch);
        ChatLine line = new(new TimelineEntry(1, chat)) { ReadMode = manual ? ReadMode.Manual : ReadMode.OnDisplay };
        MessageRow row = new(rows) { DataContext = line };
        list.Children.Add(row);
        host.Window.UpdateLayout();
        RowActions actions = Assert.Single(row.GetVisualDescendants().OfType<RowActions>());
        Assert.Equal(count, actions.Buttons.Children.Count);
        Assert.False(actions.IsHitTestVisible);
        Assert.Equal(0, actions.Opacity);
        Rect bounds = row.Bounds;
        double inset = manual ? 7 : 0;
        Assert.Equal(inset, row.BodyLeft);
        using MessageDocument body = new(line, rows.Font, images, static () => { });
        double height = body.Measure(bounds.Width - inset);
        Assert.Equal(height + (manual ? 2 : 0), bounds.Height);
        Point origin = row.BodyOrigin;

        host.Hover(row);
        Assert.True(row.IsMeasureValid);
        Assert.Equal(1, actions.Opacity);
        Assert.True(actions.IsHitTestVisible);
        Assert.Equal(bounds.Width - 4, actions.Bounds.Right);
        Assert.Equal(bounds, row.Bounds);
        Assert.Equal(origin, row.BodyOrigin);
        host.Window.MouseMove(new Point(1, 1));
        Assert.False(actions.IsHitTestVisible);
        Assert.Equal(0, actions.Opacity);
        Assert.Equal(bounds, row.Bounds);
        Assert.Equal(origin, row.BodyOrigin);
    });

    [Theory]
    [InlineData(460, 14, false)]
    [InlineData(280, 14, false)]
    [InlineData(218, 18, true)]
    public Task RichRowsMeasureAndWrapOnResize(int width, int fontSize, bool light) => ui.Run(() =>
    {
        AppSettings settings = new() { FontSize = fontSize };
        settings.SwitchPreset(DisplayPreset.Streamer);
        Palette.Apply(Application.Current!, settings, light);
        StackPanel list = new() { Margin = new Thickness(8) };
        Window window = new() { Width = width, Height = 850, Content = list, Background = Palette.Current.Surface };
        Palette.SetTextRendering(window);
        using ImageCache images = new(true);
        ChatViewModel model = new();
        model.ApplyDisplay(settings, false);
        RowHost host = new(images, new DesktopActions(window, _ => { }), model, _ => { }, _ => { });
        for (int i = 0; i < 12; i++)
        {
            LiveMessage message = SampleMessages.At(i);
            ChatLine line = new(new TimelineEntry(i + 1, message), SampleRoom.First)
            {
                ReadMode = settings.GetReadMode(message.Category!.Value)
            };
            list.Children.Add(new MessageRow(host) { DataContext = line });
        }

        try
        {
            window.Show();
            UiHost.Render(window, $"messages-{width}");
            double height = list.Children.Sum(row => row.Bounds.Height);
            Assert.All(list.Children, row => Assert.InRange(row.Bounds.Height, fontSize, 300));
            window.Width = width * 2;
            window.UpdateLayout();
            Assert.True(list.Children.Sum(row => row.Bounds.Height) <= height);
            window.Width = width;
            window.UpdateLayout();
            Assert.Equal(height, list.Children.Sum(row => row.Bounds.Height), 1);
        }
        finally
        {
            window.Close();
            Palette.Apply(Application.Current!, new AppSettings(), false);
        }
    });
}
