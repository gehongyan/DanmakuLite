using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Effects;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Captions;
using DanmakuLite.Views;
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

    [Theory]
    [InlineData(24)]
    [InlineData(200)]
    public Task HistoryAnimatesFollowWheelAndResume(int count) => host.RunTaskAsync(async () =>
    {
        Action<string, bool>? emit = null;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, token);
        });
        CaptionList history = new();
        Window window = Open(history);
        Task stream = speech.ListenAsync(1);
        List<double> positions = [];
        List<bool> reviews = [];
        ScrollViewer? viewer = null;
        history.Rows.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            viewer = (ScrollViewer)e.OriginalSource;
            positions.Add(viewer.VerticalOffset);
        }));
        history.ReviewChanged += () => reviews.Add(history.Reviewing);
        try
        {
            Assert.NotNull(emit);
            for (int i = 0; i < count; i++)
            {
                emit($"第 {i} 句", true);
            }
            await Display();
            ScrollViewer scroll = Assert.IsType<ScrollViewer>(viewer);
            double bottom = scroll.VerticalOffset;
            Assert.True(bottom > 0);
            Assert.Equal(scroll.ScrollableHeight, bottom, 1);

            positions.Clear();
            emit("新的一句", true);
            await Display();
            double after = scroll.VerticalOffset;
            Assert.Equal(scroll.ScrollableHeight, after, 1);
            Assert.Contains(positions, y => y > after - 25 && y < after);
            Assert.Empty(reviews);
            Assert.True(VirtualizingPanel.GetIsVirtualizing(history.Rows));

            positions.Clear();
            history.Rows.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
            {
                RoutedEvent = Mouse.PreviewMouseWheelEvent
            });
            await Display();
            double reviewed = scroll.VerticalOffset;
            Assert.Contains(positions, y => y > reviewed && y < after);
            Assert.True(history.Reviewing);
            string anchor = MiddleLine();
            emit("回看时的新句", true);
            await Display();
            Assert.True(history.Reviewing);
            Assert.True(scroll.VerticalOffset <= reviewed + 1);
            Assert.Equal(anchor, MiddleLine());

            positions.Clear();
            history.Resume();
            await Display();
            Assert.Contains(positions, y => y > reviewed && y < scroll.VerticalOffset);
            Assert.Equal(scroll.ScrollableHeight, scroll.VerticalOffset, 1);
            Assert.Equal([true, false], reviews);
            Motion.SetMode(window, AnimationMode.Off);
            emit("无动画", true);
            await Display();
            Assert.Equal(scroll.ScrollableHeight, scroll.VerticalOffset, 1);
            Assert.False(history.Reviewing);
        }
        finally
        {
            window.Close();
            speech.Stop();
            await stream;
        }

        string MiddleLine()
        {
            Point center = new(12, history.Rows.ActualHeight / 2);
            var hit = Assert.IsAssignableFrom<DependencyObject>(history.Rows.InputHitTest(center));
            var row = Assert.IsType<ListBoxItem>(ItemsControl.ContainerFromElement(history.Rows, hit));
            return Assert.IsType<CaptionLine>(row.DataContext).Text;
        }

        async Task Display()
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            history.Display(speech);
            window.UpdateLayout();
            await Task.Delay(180);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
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
