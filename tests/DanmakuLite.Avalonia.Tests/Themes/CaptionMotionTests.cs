using Avalonia.Input;
using Avalonia.Media;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Services.Captions;
using DanmakuLite.Views.Captions;
using CaptionHistory = DanmakuLite.Desktop.Views.Tools.CaptionHistory;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class CaptionMotionTests(UiHost ui)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task OnlySwitchingSentencesSlidesTheStrip(bool mini) => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        using ThemeHost host = new(new Border(), 336, 40);
        Window window = host.Window;
        Motion.Configure(window, AnimationMode.Always);
        DesktopActions desktop = new(window, _ => { }, true);
        Action<string, bool>? emit = null;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, token);
        });
        FeedController feed = new(context, desktop, _ => { });
        RoomTools tools = new(context, desktop, speech, () => { });
        ChatWorkspace workspace = new(window, context.Settings, feed, tools, _ => { });
        CaptionStrip strip = new(speech, workspace, desktop);
        CaptionLayout layout = new(mini, false, true, false);
        window.Content = strip;
        Task session = speech.ListenAsync(1);
        try
        {
            Assert.NotNull(emit);
            emit("开场", true);
            await Display();
            TextBlock line = Assert.Single(strip.GetVisualDescendants().OfType<TextBlock>(), b => b.Text == "开场");
            TranslateTransform offset = Assert.IsType<TranslateTransform>(line.RenderTransform);
            Assert.Equal(0, offset.Y);
            emit("第", false);
            await Display();
            Assert.True(offset.Y > 0);
            Assert.Equal("第", line.Text);
            await Settle(window);
            Assert.Equal(0, offset.Y);
            emit("第二句", true);
            await Display();
            Assert.Equal(0, offset.Y);
            Assert.Equal("第二句", line.Text);

            CaptionViewport viewport = Assert.Single(strip.GetVisualDescendants().OfType<CaptionViewport>());
            Assert.NotNull(ToolTip.GetTip(viewport));
            window.MouseWheel(host.Hover(viewport), new Vector(0, 1));
            await Display();
            Assert.True(offset.Y < 0);
            await Settle(window);
            emit("第三句", true);
            await Display();
            Assert.Equal(0, offset.Y);
            Assert.Equal("开场", line.Text);
            speech.ResumeCaptions();
            await Display();
            Assert.True(offset.Y > 0);
            Motion.Configure(window, AnimationMode.Off);
            using var frame = window.CaptureRenderedFrame();
            Assert.Equal(0, offset.Y);
            emit("第四句", true);
            await Display();
            Assert.Equal("第四句", line.Text);
            Assert.Equal(0, offset.Y);
            Assert.Equal(18, line.Bounds.Height);
        }
        finally
        {
            speech.Stop();
            await session;
            workspace.Close();
        }

        async Task Display()
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            strip.Update(layout, new Size(336, 448), false, false);
            window.UpdateLayout();
        }
    });

    [Theory]
    [InlineData(24)]
    [InlineData(200)]
    public Task HistoryAnimatesFollowWheelAndResume(int count) => ui.RunAsync(async () =>
    {
        using ThemeHost host = new(new Border(), 310, 132);
        Window window = host.Window;
        Motion.Configure(window, AnimationMode.Always);
        DesktopActions desktop = new(window, _ => { }, true);
        Action<string, bool>? emit = null;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, token);
        });
        CaptionHistory history = new(speech, desktop);
        window.Content = history;
        Task stream = speech.ListenAsync(1);
        List<double> positions = [];
        List<bool> reviews = [];
        history.ReviewChanged += () => reviews.Add(history.Reviewing);
        try
        {
            Assert.NotNull(emit);
            for (int i = 0; i < count; i++)
            {
                emit($"第 {i} 句", true);
            }
            await Display();
            ScrollViewer scroll = Assert.Single(history.GetVisualDescendants().OfType<ScrollViewer>());
            scroll.ScrollChanged += (_, _) => positions.Add(scroll.Offset.Y);
            double bottom = scroll.Offset.Y;
            Assert.True(bottom > 0);
            Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, bottom, 1);
            emit("新的一句", true);
            await Display();
            double after = scroll.Offset.Y;
            Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, after, 1);
            Assert.Contains(positions, y => y > after - 25 && y < after);
            Assert.Empty(reviews);
            Assert.True(history.GetVisualDescendants().OfType<ListBoxItem>().Count() < count);

            positions.Clear();
            window.MouseWheel(host.Hover(history), new Vector(0, 1));
            await Display();
            double reviewed = scroll.Offset.Y;
            Assert.Contains(positions, y => y > reviewed && y < after);
            Assert.True(history.Reviewing);
            string anchor = MiddleLine();
            emit("回看时的新句", true);
            await Display();
            Assert.True(history.Reviewing);
            Assert.True(scroll.Offset.Y <= reviewed + 1);
            Assert.Equal(anchor, MiddleLine());

            positions.Clear();
            history.Resume();
            await Display();
            Assert.Contains(positions, y => y > reviewed && y < scroll.Offset.Y);
            Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, scroll.Offset.Y, 1);
            Assert.Equal([true, false], reviews);
            Motion.Configure(window, AnimationMode.Off);
            emit("无动画", true);
            await Display();
            Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, scroll.Offset.Y, 1);
            Assert.False(history.Reviewing);
        }
        finally
        {
            speech.Stop();
            await stream;
        }

        string MiddleLine()
        {
            Point center = new(12, history.Bounds.Height / 2);
            var hit = Assert.IsAssignableFrom<Control>(history.InputHitTest(center));
            return Assert.IsType<CaptionLine>(hit.DataContext).Text;
        }

        async Task Display()
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            history.Display();
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            await Settle(window);
        }
    });

    private static async Task Settle(Window window)
    {
        await Task.Delay(180);
        using var frame = window.CaptureRenderedFrame();
        window.UpdateLayout();
    }
}
