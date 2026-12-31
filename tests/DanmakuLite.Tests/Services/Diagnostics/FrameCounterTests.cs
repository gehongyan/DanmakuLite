using System.Diagnostics;
using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.Tests.Services.Diagnostics;

public sealed class FrameCounterTests
{
    [Fact]
    public void ActivityExtendsTheFrameSubscriptionAndIdlingReleasesIt()
    {
        FrameCounter frames = new();
        List<bool> transitions = [];
        frames.Changed += transitions.Add;
        long second = Stopwatch.Frequency;

        frames.Tick(second);
        frames.Activity(second);
        frames.Tick(second + second / 5);
        frames.Activity(second + second / 5);
        frames.Tick(second + 2 * second / 5);
        Assert.True(frames.Active);
        frames.Tick(second + second / 2);
        frames.Tick(2 * second);

        Assert.Equal(2, frames.Count);
        Assert.False(frames.Active);
        Assert.Equal([true, false], transitions);

        frames.Activity(3 * second);
        frames.Stop();
        frames.Stop();
        Assert.Equal([true, false, true, false], transitions);
    }

    [Fact]
    public void SamplingOnlyRequestsFramesAfterRealLayoutOrPaintWork()
    {
        using PerformanceMeter meter = new(new FeedCounters(), () => 0, null);
        PerformanceMeter.Layout().Dispose();
        Assert.False(meter.Frames.Active);
        meter.Enable(true, false);
        Assert.False(meter.Frames.Active);
        PerformanceMeter.Render().Dispose();
        Assert.True(meter.Frames.Active);
        meter.Enable(false, false);
        Assert.False(meter.Frames.Active);

        meter.Enable(true, true);
        PerformanceMeter.Layout().Dispose();
        Assert.True(meter.Frames.Active);
        meter.Enable(true, false);
        Assert.True(meter.Frames.Active);
        meter.Dispose();
        Assert.False(meter.Frames.Active);
    }
}
