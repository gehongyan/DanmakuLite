using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services.Diagnostics;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Views.Diagnostics;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class PerformanceWindowTests(WpfTestHost host)
{
    [Fact]
    public Task EntryIsAvailableInTheHeaderWithoutStartingAnyRecording() => host.RunAsync(() =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            MainWindow window = new(new LocalStore(folder.FullName));
            try
            {
                Assert.Contains(window.HeaderActions.Menu.Items.OfType<MenuItem>(),
                    item => Equals(item.Header, "性能与诊断"));
                Assert.Null(window.Diagnostics.Window);
                Assert.False(Directory.Exists(Path.Combine(folder.FullName, "Diagnostics")));
            }
            finally
            {
                window.Exit();
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Fact]
    public Task ClosingAndReopeningThePanelDoesNotInterruptRecording() => host.RunTaskAsync(async () =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            FeedCounters feed = new();
            using PerformanceMonitor monitor = new(feed, () => 1_234_567,
                action => Application.Current.Dispatcher.BeginInvoke(action), folder.FullName, null);
            PerformanceWindow first = Open(monitor);
            Assert.True(monitor.Sampling);
            first.Record.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(monitor.Recording);
            first.Close();
            Assert.True(monitor.Recording);
            PerformanceWindow second = Open(monitor);
            try
            {
                Assert.Equal("停止记录", second.Record.Content);
                for (int i = 0; i < 64; i++)
                {
                    feed.Timeline.Accept(new LiveMessage(MessageKind.Chat, "模拟观众", "模拟弹幕", DateTimeOffset.Now));
                }
                await Task.Delay(1300);
                second.UpdateLayout();
                Assert.True(second.Export.IsEnabled);
                Assert.Contains("接收", second.First.Text);
                Assert.Equal("正在记录 · 关闭窗口后继续", second.Status.Text);
                Assert.True(second.RateChoice.IsVisible);
                Assert.Equal("2 秒均值", second.RateLabel.Text);
                Save(second, "wpf-metrics");
                second.Width = second.MinWidth;
                second.Height = second.MinHeight;
                second.UpdateLayout();
                Save(second, "wpf-metrics-small");
                Assert.True(second.Export.ActualWidth > 72);
                Assert.InRange(second.Record.TranslatePoint(new Point(), second).Y, 0, second.ActualHeight - 32);
                second.MemoryTrend.IsChecked = true;
                second.MemoryTrend.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(second.RateChoice.IsVisible);
                Assert.Contains("工作集", second.First.Text);
                await monitor.StopRecordingAsync();
                Assert.True(monitor.Sampling);
            }
            finally
            {
                second.Close();
            }
            Assert.False(monitor.Sampling);
            Assert.Single(Directory.GetFiles(monitor.Folder!));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    private static PerformanceWindow Open(PerformanceMonitor monitor)
    {
        PerformanceWindow window = new(monitor)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowActivated = false
        };
        window.Show();
        return window;
    }

    private static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("DANMAKU_TEST_IMAGES") is not { Length: > 0 } path)
        {
            return;
        }
        Directory.CreateDirectory(path);
        FrameworkElement view = (FrameworkElement)window.Content;
        int width = (int)Math.Ceiling(view.ActualWidth + view.Margin.Left + view.Margin.Right);
        int height = (int)Math.Ceiling(view.ActualHeight + view.Margin.Top + view.Margin.Bottom);
        RenderTargetBitmap bitmap = new(width, height, 96, 96, PixelFormats.Pbgra32);
        DrawingVisual background = new();
        using (DrawingContext drawing = background.RenderOpen())
        {
            drawing.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
        }
        bitmap.Render(background);
        bitmap.Render(view);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream output = File.Create(Path.Combine(path, name + ".png"));
        encoder.Save(output);
    }
}
