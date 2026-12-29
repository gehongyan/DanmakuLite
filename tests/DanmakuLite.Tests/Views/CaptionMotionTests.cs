using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Effects;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Captions;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class CaptionMotionTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task OnlySwitchingSentencesSlidesTheStrip(bool mini) => host.RunTaskAsync(async () =>
    {
        Action<string, bool>? emit = null;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, token);
        });
        CaptionStrip bar = new();
        CaptionLayout layout = new(mini, false, true, false);
        Window window = Open(bar);
        Task stream = speech.ListenAsync(1);
        try
        {
            Assert.NotNull(emit);
            emit("开场", true);
            await Display();
            double height = bar.Viewport.ActualHeight;
            emit("第", false);
            await Display();
            TranslateTransform offset = Assert.IsType<TranslateTransform>(bar.CaptionText.RenderTransform);
            List<double> positions = [];
            offset.Changed += (_, _) => positions.Add(offset.Y);
            await Task.Delay(230);
            Assert.Contains(positions, y => y > 0 && y < height);
            Assert.Equal(0, offset.Y);
            Assert.False(offset.HasAnimatedProperties);
            emit("第二句", true);
            await Display();
            Assert.False(offset.HasAnimatedProperties);
            Assert.Equal("第二句", bar.CaptionText.Text);

            positions.Clear();
            speech.ScrollCaptions(1);
            await Display();
            await Task.Delay(230);
            Assert.Contains(positions, y => y < 0 && y > -height);
            emit("第三句", true);
            await Display();
            Assert.Equal("开场", bar.CaptionText.Text);
            Assert.False(offset.HasAnimatedProperties);
            speech.ResumeCaptions();
            await Display();
            Assert.True(offset.HasAnimatedProperties);
            Motion.SetMode(window, AnimationMode.Off);
            Assert.Equal(0, offset.Y);
            emit("第四句", true);
            await Display();
            Assert.False(offset.HasAnimatedProperties);
            Assert.Equal("第四句", bar.CaptionText.Text);
            Assert.Equal(height, bar.Viewport.ActualHeight);
        }
        finally
        {
            window.Close();
            speech.Stop();
            await stream;
        }

        async Task Display()
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            bar.Prepare(speech, true);
            bar.Display(layout, new(), 336, 0);
            window.UpdateLayout();
        }
    });

    private static Window Open(FrameworkElement content)
    {
        Window window = new()
        {
            Width = 336,
            Height = 178,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -18000,
            Top = -18000,
            Content = content
        };
        Motion.SetMode(window, AnimationMode.Always);
        window.Show();
        return window;
    }
}
