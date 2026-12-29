using Avalonia.Media;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Services.Captions;
using DanmakuLite.Views.Captions;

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

    private static async Task Settle(Window window)
    {
        await Task.Delay(180);
        using var frame = window.CaptureRenderedFrame();
        window.UpdateLayout();
    }
}
