using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Models.Layout;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessagePaneTests(UiHost ui)
{
    [Fact]
    public Task FullHistoryKeepsTheTailAndReusesVisibleRows() => ui.Run(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset(DisplayPreset.Streamer);
        Palette.Apply(Application.Current!, settings, false);
        Window window = new() { Width = 430, Height = 410, Background = Palette.Current.Surface };
        Palette.SetTextRendering(window);
        using ImageCache images = new(true);
        ChatViewModel model = new();
        model.ApplyDisplay(settings, false);
        FeedProjection projection = new();
        MessageTimeline timeline = new();
        projection.Subscriptions.Apply(settings, timeline);
        projection.Attach(timeline, SampleRoom.First);
        RowHost host = new(images, new DesktopActions(window, _ => { }), model, projection.ToggleRead,
            line => projection.SetPin(line, !line.IsPinned));
        MessagePane pane = new(FeedGroup.Messages, null, true, false, host, projection.Invalidate, projection.MarkRead);
        int prepared = 0;
        pane.Messages.ContainerPrepared += (_, _) => prepared++;
        window.Content = pane;

        void Refresh()
        {
            projection.Refresh([pane.Feed], true, null, true);
            pane.Refresh(null, null, false, true);
            window.UpdateLayout();
        }

        void CheckTail()
        {
            ListBox list = pane.Messages;
            Control? last = list.ContainerFromIndex(list.ItemCount - 1);
            Assert.NotNull(last);
            Assert.Same(pane.Feed.Items[^1], last.DataContext);
            Point? bottom = last.TranslatePoint(new Point(0, last.Bounds.Height), list);
            Assert.NotNull(bottom);
            Assert.InRange(Math.Abs(list.Bounds.Height - bottom.Value.Y), 0, 1.5);
            Assert.InRange(list.GetRealizedContainers().Count(), 2, 25);
        }

        try
        {
            window.Show();
            for (int i = 0; i < 500; i++)
            {
                timeline.Accept(SampleMessages.At(i));
            }

            Refresh();
            UiHost.Render(window, "timeline");
            CheckTail();
            Assert.InRange(prepared, 2, 30);
            prepared = 0;
            for (int i = 500; i < 600; i++)
            {
                timeline.Accept(SampleMessages.At(i));
                Refresh();
                CheckTail();
            }
            Assert.InRange(prepared, 100, 110);
            pane.SetPaused(true);
            pane.Viewport.Offset -= new Vector(0, 164);
            window.UpdateLayout();
            long anchor = pane.Messages.GetRealizedContainers().Select(item => ((ChatLine)item.DataContext!).Sequence)
                .Min();
            for (int i = 600; i < 630; i++)
            {
                timeline.Accept(SampleMessages.At(i));
            }
            Refresh();
            Assert.Equal(30, projection.Waiting);
            Assert.Contains(pane.Messages.GetRealizedContainers(), item =>
                item.DataContext is ChatLine line && line.Sequence == anchor);
            pane.SetPaused(false);
            Refresh();
            CheckTail();
            foreach (int width in new[] { 242, 354, 601, 310, 425 })
            {
                window.Width = width;
                window.UpdateLayout();
                CheckTail();
            }
        }
        finally
        {
            window.Close();
        }
    });
}
