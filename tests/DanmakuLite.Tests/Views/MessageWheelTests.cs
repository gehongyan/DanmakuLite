using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MessageWheelTests(WpfTestHost host)
{
    private const double OffsetTolerance = 1e-6;
    private static readonly LiveMessage Sample = new(MessageKind.Chat, "模拟观众", "晚上好", DateTimeOffset.UnixEpoch);

    private static HwndSource CreateWindow() => new(new HwndSourceParameters("Message wheel")
    {
        WindowStyle = 0,
        Width = 400,
        Height = 520
    });

    private static async Task<(ChatView View, MessagePane Pane, MessageStackPanel Panel)> OpenAsync(
        HwndSource window, MessageTimeline timeline, AnimationMode mode)
    {
        ChatView view = new();
        view.Configure(new AppSettings { AnimationMode = mode }, false);
        view.Attach(101, timeline);
        view.Status(true, true);
        window.RootVisual = view;
        for (int i = 0; i < 80; i++)
        {
            timeline.Accept(Sample);
        }
        view.Refresh();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        MessagePane pane = Assert.Single(view.Workspace.Panes);
        var container = pane.Feed.ItemContainerGenerator.ContainerFromIndex(79);
        ListBoxItem last = Assert.IsType<ListBoxItem>(container);
        var panel = Assert.IsType<MessageStackPanel>(VisualTreeHelper.GetParent(last));
        return (view, pane, panel);
    }

    private static void Wheel(MessageStackPanel panel, int delta)
    {
        ScrollViewer scroll = panel.ScrollOwner;
        scroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent
        });
        scroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta)
        {
            RoutedEvent = Mouse.MouseWheelEvent
        });
        scroll.UpdateLayout();
    }

    [Fact]
    public Task WheelKeepsNativeDistanceAndReturnsToFollowingAtTheBottom() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        var (view, pane, panel) = await OpenAsync(window, new MessageTimeline(), AnimationMode.Off);
        double bottom = panel.VerticalOffset;
        Wheel(panel, 120);
        double native = panel.VerticalOffset;
        Assert.True(native < bottom);
        Assert.True(pane.Paused);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        Wheel(panel, -120);
        Assert.False(pane.Paused);
        Assert.InRange(Math.Abs(panel.VerticalOffset - bottom), 0, 1);

        view.Configure(new AppSettings { AnimationMode = AnimationMode.Always }, false);
        Wheel(panel, 120);
        Assert.True(pane.Paused);
        Assert.Equal(native, panel.VerticalOffset, tolerance: OffsetTolerance);
        Assert.True(panel.RenderTransform.Value.OffsetY < 0);
        Assert.True(panel.IsWheelScrolling);
        await Task.Delay(180);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        Assert.False(panel.IsWheelScrolling);
        Wheel(panel, -120);
        Assert.InRange(Math.Abs(panel.VerticalOffset - bottom), 0, 1);
        Assert.False(pane.Paused);
        Assert.True(panel.RenderTransform.Value.OffsetY > 0);
        await Task.Delay(180);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
    });

    [Fact]
    public Task RepeatedWheelStepsCoverTheViewportAndNeverLeaveAQueue() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        var (_, pane, panel) = await OpenAsync(window, new MessageTimeline(), AnimationMode.Always);
        for (int i = 0; i < 24; i++)
        {
            Wheel(panel, i % 6 < 4 ? 120 : -120);
            Assert.True(pane.Paused);
            int count = VisualTreeHelper.GetChildrenCount(panel);
            Assert.InRange(count, 1, 38);
            double top = double.MaxValue;
            double bottom = double.MinValue;
            for (int j = 0; j < count; j++)
            {
                if (VisualTreeHelper.GetChild(panel, j) is ListBoxItem { IsVisible: true } row)
                {
                    double y = row.TranslatePoint(default, pane.Feed).Y;
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y + row.ActualHeight);
                }
            }
            Assert.True(top <= 2);
            Assert.True(bottom >= pane.Feed.ActualHeight - 2);
            await Task.Delay(18);
        }
        double target = panel.VerticalOffset;
        await Task.Delay(180);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        Assert.Equal(target, panel.VerticalOffset);
        Assert.False(panel.IsWheelScrolling);
    });

    [Fact]
    public Task WheelReversesWithoutQueuingAndLiveTrafficDoesNotMoveHistory() => host.RunTaskAsync(async () =>
    {
        using HwndSource window = CreateWindow();
        MessageTimeline timeline = new();
        var (view, pane, panel) = await OpenAsync(window, timeline, AnimationMode.Always);
        Wheel(panel, 120);
        double first = panel.VerticalOffset;
        Wheel(panel, 120);
        double second = panel.VerticalOffset;
        Assert.True(second < first);
        Assert.True(panel.RenderTransform.Value.OffsetY < 0);
        timeline.Accept(Sample);
        view.Refresh(live: true);
        Assert.Equal(80, pane.Feed.Items.Count);
        Assert.True(panel.IsWheelScrolling);
        Assert.Equal(second, panel.VerticalOffset);
        Wheel(panel, -120);
        Assert.Equal(first, panel.VerticalOffset, tolerance: OffsetTolerance);
        Assert.True(pane.Paused);
        await Task.Delay(180);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        Assert.Equal(first, panel.VerticalOffset, tolerance: OffsetTolerance);
        Wheel(panel, 120);
        Assert.True(panel.IsWheelScrolling);
        view.Configure(new AppSettings { AnimationMode = AnimationMode.Off }, false);
        Assert.False(panel.IsWheelScrolling);
        Assert.True(panel.RenderTransform.Value.IsIdentity);
        Assert.True(pane.Paused);
    });
}
