using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Models.Layout;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessageInteractionTests(UiHost ui)
{
    [Fact]
    public Task UndoExpandsTheInsetFromItsCurrentPositionAndHonorsDisabledMotion() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            Motion.Configure(window, AnimationMode.Always);
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            window.UpdateLayout();
            MessageRow row = window.Shell.Timeline.Feed.Panes
                .SelectMany(pane => pane.Messages.GetRealizedContainers())
                .OfType<MessageRow>()
                .First(item => item.DataContext is ChatLine { CanMarkRead: true, IsMarkedRead: false });
            ChatLine line = Assert.IsType<ChatLine>(row.DataContext);
            Button button = row.GetVisualDescendants().OfType<Button>()
                .Single(item => AutomationProperties.GetName(item) == "标为已读");

            Point point = row.TranslatePoint(new Point(6, row.Bounds.Height / 2), window)!.Value;
            window.MouseMove(point);
            Assert.True(row.IsPointerOver);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(line.IsMarkedRead);
            Assert.Equal(7, row.BodyLeft);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(line.IsMarkedRead);
            Assert.Equal(7, row.BodyLeft);
            Motion.Configure(window, AnimationMode.Off);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(0, row.BodyLeft);
            Motion.Configure(window, AnimationMode.Always);
            Rect bounds = row.Bounds;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(line.IsMarkedRead);
            Assert.Equal(0, row.BodyLeft);
            await Task.Delay(150);
            using var frame = window.CaptureRenderedFrame();
            Assert.Equal(7, row.BodyLeft);
            Assert.Equal(bounds, row.Bounds);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task RecycledButtonsReadAndPinOnlyTheirCurrentMessage() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            FeedController feed = window.Shell.Timeline.Feed;
            await Flush();
            MessageRow row = VisibleManualRow();
            ChatLine first = Assert.IsType<ChatLine>(row.DataContext);
            int unread = feed.TotalUnread;
            Button read = Find(row, "标为已读");
            Assert.Equal(7, row.BodyLeft);
            Size size = row.Bounds.Size;
            Rect action = read.Bounds;
            Click(read);
            await Flush();
            Assert.True(first.IsMarkedRead);
            Assert.Equal(unread - 1, feed.TotalUnread);
            Assert.False(first.IsPinned);
            Button receipt = Find(row, "标为未读");
            Assert.Equal(0, row.BodyLeft);
            Assert.Equal(size, row.Bounds.Size);
            Assert.Equal(action, receipt.Bounds);
            Assert.Equal("已读", receipt.Content);
            Assert.Single(receipt.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>(),
                icon => icon.Name == "ReceiptCheck");

            UiHost.Render(window, "pin-hover");
            Button pin = Find(row, "置顶消息");
            Assert.Equal(30, pin.Bounds.Width);
            Assert.Equal(receipt.Bounds.Height, pin.Bounds.Height);
            var glyph = Assert.IsType<Avalonia.Controls.Shapes.Path>(pin.Content);
            Assert.Null(glyph.Fill);
            Assert.Same(first, row.DataContext);
            Click(pin);
            await Flush();
            Assert.True(first.IsPinned);
            Assert.Equal(Palette.Current.Gold.Color, Assert.IsAssignableFrom<ISolidColorBrush>(glyph.Fill).Color);
            Assert.Contains(feed.Panes, pane => pane.Feed.Pinned.Contains(first));
            Assert.Contains(feed.Panes, pane => pane.Feed.Items.Contains(first));

            window.MouseMove(new Point(32, 26));
            await Flush();
            RowActions actions = Assert.Single(row.GetVisualDescendants().OfType<RowActions>());
            Assert.False(actions.IsHitTestVisible);
            Assert.Equal(0, actions.Opacity);
            for (int i = 96; i < 240; i++)
            {
                feed.Timeline.Accept(SampleMessages.At(i));
                feed.Tick();
                window.UpdateLayout();
            }
            await Flush();
            MessageRow after = VisibleManualRow();
            ChatLine next = Assert.IsType<ChatLine>(after.DataContext);
            Assert.NotSame(first, next);
            Assert.False(next.IsMarkedRead);
            Assert.False(next.IsPinned);
            Assert.Equal(7, after.BodyLeft);
            Assert.Null(Find(after, "标为已读").ContentTemplate);
            Click(Find(after, "标为已读"));
            await Flush();
            Assert.True(next.IsMarkedRead);
            Assert.True(first.IsMarkedRead && first.IsPinned);
            Assert.False(next.IsPinned);

            window.Context.Settings.OnlyUnread = true;
            window.Shell.ApplySettings();
            await Flush();
            Assert.All(feed.Panes.SelectMany(pane => pane.Feed.Items),
                line => Assert.True(line.CanMarkRead && !line.IsMarkedRead));
            Button all = Assert.Single(window.Shell.Header.Strip.Children.OfType<Button>(),
                button => ToolTip.GetTip(button) as string == $"全部已读 · {feed.TotalUnread} 条未读");
            Assert.True(all.IsEnabled);
            Click(all);
            await Flush();
            Assert.Equal(0, feed.TotalUnread);
            Assert.False(all.IsEnabled);
            Assert.False(window.Shell.Commands.Enabled(ToolbarAction.MarkRead));
            Assert.All(feed.Panes, pane => Assert.Empty(pane.Feed.Items));
            feed.Timeline.Accept(new LiveMessage(MessageKind.Gift, "观众", "小礼物", DateTimeOffset.UtcNow));
            feed.Tick();
            await Flush();
            Assert.True(all.IsEnabled);
            Assert.Equal("全部已读 · 1 条未读", ToolTip.GetTip(all));
        }
        finally
        {
            window.Close();
        }

        MessageRow VisibleManualRow() => window.Shell.Timeline.Feed.Panes
            .SelectMany(pane => pane.Messages.GetRealizedContainers())
            .OfType<MessageRow>()
            .Where(row => row.Bounds.Top > 50
                && row.DataContext is ChatLine { CanMarkRead: true, IsMarkedRead: false })
            .OrderByDescending(row => row.Bounds.Top).First();

        static Button Find(MessageRow row, string label) => row.GetVisualDescendants().OfType<Button>()
            .Single(button => button.IsVisible && AutomationProperties.GetName(button) == label);

        void Click(Control control)
        {
            Point at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2),
                window) ?? throw new InvalidOperationException("按钮未连接到窗口");
            window.MouseMove(at);
            Assert.True(control.IsPointerOver, $"Pointer at {at}, button {control.Bounds} was not targeted.");
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
        }

        async Task Flush()
        {
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
        }
    });

    [Fact]
    public Task MovingBetweenTabsRestoresTheTailAndKeepsTheSelectedTabVisible() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Width = 280;
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            var timeline = window.Shell.Timeline;
            Assert.False(timeline.Workspace.Split);
            for (int i = 96; i < 696; i++)
            {
                timeline.Feed.Timeline.Accept(SampleMessages.At(i));
            }
            timeline.Feed.Tick();
            window.UpdateLayout();
            var previous = Assert.Single(timeline.Feed.Panes).Feed.Items;
            Assert.True(previous.Count > 100);
            int notifications = 0;
            previous.CollectionChanged += (_, _) => notifications++;
            foreach (FeedGroup group in new[] { FeedGroup.Gift, FeedGroup.SuperChat, FeedGroup.Chat, FeedGroup.None })
            {
                timeline.Workspace.Select(group);
                window.UpdateLayout();
                Assert.Equal(group, timeline.Workspace.Choice);
                ListBox list = Assert.Single(timeline.Feed.Panes).Messages;
                Control? last = list.ContainerFromIndex(list.ItemCount - 1);
                Assert.NotNull(last);
                Assert.True(last.IsEffectivelyVisible);
                Assert.Equal(list.Items[^1], last.DataContext);
            }
            Assert.Equal(1, notifications);
        }
        finally
        {
            window.Close();
        }
    });
}
