using DanmakuLite.Presentation.Virtualization;

namespace DanmakuLite.Tests.Views;

public sealed class CaptionScrollTests
{
    [Fact]
    public void RollingHistoryAccumulatesOnlyNewRowsAndKeepsTheRemainingDistance()
    {
        CaptionScroll scroll = new();
        Assert.False(scroll.Observe(1, 200, true));
        Assert.True(scroll.Observe(2, 200, true));
        Assert.True(scroll.Observe(3, 200, true));
        double start = scroll.FollowStart(500, 500, index => index == 199 ? 45 : 26);
        Assert.Equal(429, start);
        scroll.Move(start, 500, 120, 1.5, true);
        Assert.True(scroll.Active);
        Assert.True(scroll.Observe(4, 200, true));
        start = scroll.FollowStart(490, 500, _ => 26);
        Assert.Equal(464, start);
        scroll.Move(start, 500, 120, 1.5, true);
        Assert.Equal(500, scroll.Next(false));
        Assert.False(scroll.Active);
        Assert.False(scroll.Observe(4, 201, true));
        Assert.False(scroll.Observe(5, 200, true));
    }

    [Fact]
    public void ReviewCompensatesForTheSameVisibleLineOnlyUntilItExpires()
    {
        CaptionScroll scroll = new();
        scroll.Observe(1, 200, false);
        scroll.Remember(5, 40);
        scroll.Observe(2, 200, false);
        Assert.True(scroll.Restoring);
        Assert.Equal(54, scroll.Restore(80, index => index == 3 ? 14 : null));
        Assert.False(scroll.Restoring);
        scroll.Observe(6, 200, false);
        Assert.Equal(0, scroll.Restore(54, _ => null));
        scroll.Reset();
        Assert.False(scroll.Observe(500, 200, true));
        Assert.False(scroll.Restoring);
    }

    [Fact]
    public void QuickWheelStepsAccumulateAndChangeDirectionAtTheCurrentPosition()
    {
        CaptionScroll scroll = new();
        scroll.Wheel(300, 300, 90, 1.25, 1, 3);
        Assert.Equal(252, scroll.Target);
        scroll.Wheel(290, 300, 90, 1.25, 1, 3);
        Assert.Equal(204, scroll.Target);
        scroll.Wheel(244, 300, 90, 1.25, -0.5, 3);
        Assert.Equal(268, scroll.Target);
        scroll.Wheel(261, 300, 90, 1.25, -1, -1);
        Assert.Equal(300, scroll.Target);
        scroll.Stop();
        Assert.False(scroll.Active);
        scroll.Move(0, 190, 90, 1.25, false);
        Assert.Equal(190, scroll.Next(true));
    }
}
