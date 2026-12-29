using Avalonia.Automation;
using Avalonia.Input;
using DanmakuLite.Desktop.Controls.Virtualization;
using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessageRecyclingTests(UiHost ui)
{
    [Fact]
    public Task HiddenRowsAreBoundedAndReleaseTheirMessageAndAccessibleName() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            FeedController feed = window.Shell.Timeline.Feed;
            MessagePane pane = feed.Panes.First();
            int attached = 0;
            pane.Messages.ContainerPrepared += (_, args) =>
            {
                Assert.True(args.Container.IsVisible);
                Assert.Same(pane.Feed.Items[args.Index], args.Container.DataContext);
            };
            pane.Viewport.Children.CollectionChanged += (_, args) => attached += args.NewItems?.Count ?? 0;
            for (int i = 96; i < 336; i++)
            {
                feed.Timeline.Accept(SampleMessages.At(i));
                feed.Tick();
                window.UpdateLayout();
            }
            Assert.InRange(attached, 0, 30);
            pane.Height = 2200;
            window.UpdateLayout();
            Assert.True(pane.Messages.GetRealizedContainers().Count() > FeedPanel.SpareLimit);
            pane.Height = 160;
            window.UpdateLayout();
            MessageRow[] hidden = pane.Viewport.Children.OfType<MessageRow>().Where(row => !row.IsVisible).ToArray();
            Assert.Equal(FeedPanel.SpareLimit, hidden.Length);
            Assert.All(hidden, row =>
            {
                Assert.Null(row.DataContext);
                Assert.Null(row.Content);
                Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(row)));
                Assert.Equal(-1, pane.Messages.IndexFromContainer(row));
                Assert.False(row.IsEffectivelyVisible);
            });
            Assert.Equal(pane.Viewport.Children.Count - hidden.Length, pane.Messages.GetRealizedContainers().Count());
            pane.ClearValue(Control.HeightProperty);
            window.UpdateLayout();
            Assert.All(pane.Messages.GetRealizedContainers(), control =>
            {
                Assert.True(control.IsEffectivelyVisible);
                int index = pane.Messages.IndexFromContainer(control);
                Assert.Same(pane.Feed.Items[index], control.DataContext);
            });
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ReleasingAfterThePressedRowScrollsAwayNeverMarksItsReplacement() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            window.UpdateLayout();
            FeedController feed = window.Shell.Timeline.Feed;
            MessageRow row = feed.Panes.SelectMany(pane => pane.Messages.GetRealizedContainers())
                .OfType<MessageRow>().First(item => item.Bounds.Top > 20
                    && item.DataContext is ChatLine { CanMarkRead: true, IsMarkedRead: false });
            ChatLine first = Assert.IsType<ChatLine>(row.DataContext);
            Button read = row.GetVisualDescendants().OfType<Button>()
                .Single(button => AutomationProperties.GetName(button) == "标为已读");
            Point at = read.TranslatePoint(new Point(read.Bounds.Width / 2, read.Bounds.Height / 2), window)
                ?? throw new InvalidOperationException("已读按钮未显示。");
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            Assert.True(read.IsPressed);
            for (int i = 96; i < 224; i++)
            {
                feed.Timeline.Accept(SampleMessages.At(i));
                feed.Tick();
                window.UpdateLayout();
            }
            Assert.False(row.IsAttachedToVisualTree());
            int pending = feed.TotalUnread;
            window.MouseUp(at, MouseButton.Left);
            window.UpdateLayout();
            Assert.Equal(pending, feed.TotalUnread);
            Assert.False(first.IsMarkedRead);
        }
        finally
        {
            window.Close();
        }
    });
}
