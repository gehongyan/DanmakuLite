using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

public sealed class ResizePreviewTimingTests
{
    [Fact]
    public void CheapLayoutsIncreaseTheRateGraduallyAndStopAtTheMinimumInterval()
    {
        ResizePreviewTiming timing = new();
        Assert.Equal(TimeSpan.FromMilliseconds(80), timing.DelayAfter(TimeSpan.Zero));

        TimeSpan cost = TimeSpan.FromMilliseconds(2);
        timing.RecordLayout(cost);
        TimeSpan first = timing.DelayAfter(TimeSpan.Zero) + cost;
        Assert.InRange(first.TotalMilliseconds, 50, 60);
        timing.RecordLayout(cost);
        Assert.True(timing.DelayAfter(TimeSpan.Zero) + cost < first);

        for (int i = 0; i < 12; i++)
        {
            timing.RecordLayout(cost);
        }
        Assert.Equal(TimeSpan.FromMilliseconds(16), timing.DelayAfter(TimeSpan.Zero) + cost);
    }

    [Fact]
    public void BusyLayoutBacksOffImmediatelyAndRecoversWithoutJumpingToFullSpeed()
    {
        ResizePreviewTiming timing = new();
        timing.RecordLayout(TimeSpan.FromMilliseconds(4));
        timing.RecordLayout(TimeSpan.FromMilliseconds(60));
        Assert.Equal(TimeSpan.FromMilliseconds(120), timing.DelayAfter(TimeSpan.Zero));

        TimeSpan recoveredCost = TimeSpan.FromMilliseconds(6);
        timing.RecordLayout(recoveredCost);
        Assert.Equal(TimeSpan.FromMilliseconds(126), recoveredCost + timing.DelayAfter(TimeSpan.Zero));
        for (int i = 0; i < 20; i++)
        {
            timing.RecordLayout(recoveredCost);
        }
        Assert.InRange(timing.DelayAfter(TimeSpan.Zero).TotalMilliseconds, 12, 13);
    }

    [Theory]
    [InlineData(0, 80)]
    [InlineData(45, 35)]
    [InlineData(79, 1)]
    [InlineData(80, 0)]
    [InlineData(400, 0)]
    public void OnlyRemainingIdleTimeIsScheduled(int idle, int wait)
    {
        ResizePreviewTiming timing = new();
        timing.RecordLayout(TimeSpan.FromMilliseconds(40));
        Assert.Equal(TimeSpan.FromMilliseconds(wait), timing.DelayAfter(TimeSpan.FromMilliseconds(idle)));
    }

    [Theory]
    [InlineData(75, 125)]
    [InlineData(120, 80)]
    [InlineData(200, 80)]
    [InlineData(500, 80)]
    public void LongLayoutsLeaveAnInputGapEvenAfterExceedingTheInterval(int cost, int expectedRest)
    {
        ResizePreviewTiming timing = new();
        timing.RecordLayout(TimeSpan.FromMilliseconds(cost));
        Assert.Equal(TimeSpan.FromMilliseconds(expectedRest), timing.DelayAfter(TimeSpan.Zero));
    }

    [Fact]
    public void SeparateWindowsAndNewDragsStartAtTheDefault()
    {
        ResizePreviewTiming first = new();
        ResizePreviewTiming second = new();
        first.RecordLayout(TimeSpan.FromMilliseconds(55));
        Assert.Equal(TimeSpan.FromMilliseconds(110), first.DelayAfter(TimeSpan.Zero));
        Assert.Equal(TimeSpan.FromMilliseconds(80), second.DelayAfter(TimeSpan.Zero));
        first.Reset();
        Assert.Equal(TimeSpan.FromMilliseconds(80), first.DelayAfter(TimeSpan.Zero));
        first.RecordLayout(TimeSpan.FromMilliseconds(5));
        second.RecordLayout(TimeSpan.FromMilliseconds(5));
        Assert.Equal(second.DelayAfter(TimeSpan.Zero), first.DelayAfter(TimeSpan.Zero));
    }
}
