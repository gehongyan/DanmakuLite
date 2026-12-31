using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Views.Diagnostics;
using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class PerformanceWindowTests(UiHost ui)
{
    [Fact]
    public Task SettingsReturnsToChatAndTheSameMonitorFollowsHideAndRestore() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Flush(window);
            var shell = window.Shell;
            Assert.Equal(Screen.Chat, shell.Page);
            Size original = window.ClientSize;
            shell.Navigate(Screen.Settings);
            await Flush(window);
            Find(window, "实时诊断").BringIntoView();
            await Flush(window);
            UiHost.Render(window, "ava-metrics-settings");
            Click(window, "实时诊断");
            await Flush(window);
            Assert.Equal(Screen.Chat, shell.Page);
            Assert.Equal(original, window.ClientSize);
            PerformanceWindow monitor = Assert.IsType<PerformanceWindow>(shell.Diagnostics.Window);
            Assert.True(monitor.IsVisible);
            Assert.True(window.IsEnabled);
            Assert.Contains(shell.Header.RoomMenu().OfType<MenuItem>(), item => Equals(item.Header, "性能与诊断"));
            shell.Diagnostics.Open();
            Assert.Same(monitor, shell.Diagnostics.Window);

            for (int batch = 0; batch < 12; batch++)
            {
                for (int i = 0; i <= batch; i++)
                {
                    shell.Timeline.Feed.Timeline.Accept(new LiveMessage(
                        MessageKind.Chat, "模拟观众", "这是压力测试消息", DateTimeOffset.Now));
                }
                shell.Timeline.Feed.Tick();
                window.UpdateLayout();
                await Task.Delay(100);
            }
            await Flush(monitor);
            Button interval = monitor.GetVisualDescendants().OfType<Button>()
                .Single(item => AutomationProperties.GetName(item) == "消息统计粒度");
            Assert.True(interval.IsVisible);
            Assert.Contains(interval.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "2 秒均值");
            UiHost.Render(monitor, "ava-metrics");
            Assert.True(Find(monitor, "导出报告").IsEnabled);
            ClickAt(monitor, interval);
            await Flush(monitor);
            MenuItem choice = monitor.GetVisualDescendants().OfType<MenuItem>()
                .Single(item => Equals(item.Header, "5 秒均值"));
            ClickAt(monitor, choice);
            await Flush(monitor);
            Assert.DoesNotContain(choice, monitor.GetVisualDescendants());
            Assert.Equal(5, shell.Settings.MessageRateSeconds);
            Assert.Contains(interval.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "5 秒均值");
            Click(monitor, "排版");
            Assert.False(interval.IsVisible);
            UiHost.Render(monitor, "ava-metrics-layout");
            Click(monitor, "内存");
            monitor.Width = monitor.MinWidth;
            monitor.Height = monitor.MinHeight;
            await Flush(monitor);
            UiHost.Render(monitor, "ava-metrics-small");
            Button export = Find(monitor, "导出报告");
            Assert.True(export.Bounds.Width > 72);
            Assert.InRange(export.TranslatePoint(default, monitor)!.Value.Y, 0, monitor.ClientSize.Height - 32);
            Click(monitor, "重置统计");
            Assert.False(Find(monitor, "导出报告").IsEnabled);

            window.Hide();
            Assert.False(monitor.IsVisible);
            window.Show();
            await Flush(window);
            Assert.True(monitor.IsVisible);
            monitor.Close();
            Assert.Null(shell.Diagnostics.Window);
            shell.Diagnostics.Open();
            Assert.NotSame(monitor, shell.Diagnostics.Window);
        }
        finally
        {
            window.Close();
        }
        Assert.Null(window.Shell.Diagnostics.Window);
    });

    [Fact]
    public Task ClosingTheToolDoesNotStopBackgroundRecording() => ui.RunAsync(async () =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            using PerformanceMonitor monitor = new(new FeedCounters(), () => 0,
                action => Dispatcher.UIThread.Post(action), folder.FullName, null);
            PerformanceWindow window = new(monitor);
            window.Show();
            Click(window, "开始记录");
            Assert.True(monitor.Recording);
            window.Close();
            Assert.True(monitor.Sampling);
            PerformanceWindow second = new(monitor);
            second.Show();
            Assert.True(Find(second, "停止记录").IsEnabled);
            await monitor.StopRecordingAsync();
            second.Close();
            Assert.False(monitor.Sampling);
            Assert.Single(Directory.GetFiles(monitor.Folder!));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    private static void ClickAt(Window window, Control control)
    {
        Point center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2),
            window)!.Value;
        window.MouseMove(center);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
    }

    private static void Click(Window window, string name) =>
        Find(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static Button Find(Window window, string name) => window.GetVisualDescendants().OfType<Button>()
        .Single(button => Equals(button.Content, name));

    private static async Task Flush(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }
}
