using System.Diagnostics.Metrics;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Services.Diagnostics;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Tests.Services.Diagnostics;

[Collection(nameof(MeterListenerCollection))]
public sealed class PerformanceMeterTests
{
    [Fact]
    public void MeasurementWindowsAreIndependentAndQuantilesUseNearestRank()
    {
        using Meter meter = new("test");
        DurationStream stream = new(meter.CreateHistogram<double>("test.duration"));
        stream.Enable(true, false);
        stream.Begin().Dispose();
        stream.Enable(true, true);
        stream.Begin().Dispose();
        Assert.Equal(2, stream.Take(false).Count);
        Assert.Equal(1, stream.Take(true).Count);
        stream.Enable(false, false);
        stream.Begin().Dispose();
        Assert.Equal(0, stream.Take(false).Count);

        DurationBuffer buffer = new();
        for (int i = 100; i > 0; i--)
        {
            buffer.Add(i);
        }
        Assert.Equal(new DurationSummary(100, 50.5, 99, 100), buffer.Take());
        Assert.Equal(default, buffer.Take());
    }

    [Fact]
    public void ListenerReadsCountersAndTimingsWithoutOpeningTheMonitor()
    {
        using MeterListener listener = new();
        Dictionary<string, double> values = [];
        using PerformanceMeter meter = new(new FeedCounters(), () => 256, null);
        listener.InstrumentPublished = (instrument, target) =>
        {
            if (instrument.Meter.Name == PerformanceMeter.Name)
            {
                target.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((i, v, _, _) => values[i.Name] = v);
        listener.SetMeasurementEventCallback<int>((i, v, _, _) => values[i.Name] = v);
        listener.SetMeasurementEventCallback<double>((i, v, _, _) => values[i.Name] = v);
        listener.Start();
        meter.Feed.Timeline.Accept(new LiveMessage(MessageKind.Chat, "昵称", "内容", DateTimeOffset.Now));
        PerformanceMeter.Layout().Dispose();
        PerformanceMeter.Render().Dispose();
        listener.RecordObservableInstruments();

        Assert.Equal(1, values["danmakulite.events.received"]);
        Assert.Equal(1, values["danmakulite.messages.pending"]);
        Assert.Equal(1, values["danmakulite.history.count"]);
        Assert.Equal(500, values["danmakulite.history.capacity"]);
        Assert.Equal(0, values["danmakulite.history.extra"]);
        Assert.Equal(256, values["danmakulite.images.memory"]);
        Assert.True(values["danmakulite.layout.duration"] >= 0);
        Assert.True(values["danmakulite.render.duration"] >= 0);
        Assert.Equal(0, meter.TakeLayout(false).Count);
    }

    [Fact]
    public void DisplayCountsOnceAcrossReplaysAndPanesAndSeparatesPausingFromBacklog()
    {
        FeedProjection projection = new();
        MessageTimeline timeline = new(2);
        projection.Subscriptions.Apply(new AppSettings(), projection.Timeline);
        projection.Attach(timeline, 0);
        PaneFeed[] panes = [new(FeedGroup.Chat), new(FeedGroup.All)];
        LiveMessage item = new(MessageKind.Chat, "昵称", "文字", DateTimeOffset.Now, "1");
        timeline.Accept(item);
        timeline.Accept(item);
        Assert.Equal(new FeedTotals(2, 0, 0, 1, 1, 2), projection.Counters.Read());
        projection.Refresh(panes, true, null, true);
        projection.Invalidate();
        projection.Refresh(panes, true, null, true);
        Assert.Equal(new FeedTotals(2, 1, 0, 0, 1, 2), projection.Counters.Read());

        foreach (PaneFeed pane in panes)
        {
            pane.Paused = true;
        }
        timeline.Accept(item with { Id = "2" });
        timeline.Accept(item with { Id = "3" });
        projection.Refresh(panes, true, null, true);
        Assert.Equal(new FeedTotals(4, 1, 1, 0, 2, 2), projection.Counters.Read());

        panes[1].Paused = false;
        projection.Invalidate();
        projection.Refresh(panes, true, null, true);
        Assert.Equal(new FeedTotals(4, 3, 1, 0, 2, 2), projection.Counters.Read());
        projection.Attach(new MessageTimeline(), 0);
        Assert.Equal(new FeedTotals(4, 3, 1, 0, 0, 500), projection.Counters.Read());
    }
}
