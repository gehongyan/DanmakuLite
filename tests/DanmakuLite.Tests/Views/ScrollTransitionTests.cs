using DanmakuLite.Presentation.Virtualization;

namespace DanmakuLite.Tests.Views;

public sealed class ScrollTransitionTests
{
    [Theory]
    [InlineData(1, 96)]
    [InlineData(1.25, -32.4)]
    [InlineData(1.5, 133.8)]
    [InlineData(2, -48)]
    public void WheelAndSingleAppendSettleWithinNinetyMillisecondsAtPhysicalPixels(double scale, double distance)
    {
        ScrollTransition slide = new(distance, scale, false, 80, TimeSpan.Zero);
        double last = slide.Start;
        for (int ms = 0; ms < 90; ms += 7)
        {
            double value = slide.At(ms);
            Assert.InRange(Math.Abs(value), 0, Math.Abs(last));
            Assert.Equal(Math.Round(value * scale), value * scale, 7);
            Assert.True(value == 0 || Math.Sign(value) == Math.Sign(distance));
            last = value;
        }
        Assert.Equal(0, slide.At(90));
        Assert.Equal(0, slide.At(2000));
    }

    [Theory]
    [InlineData(80, 0, 80)]
    [InlineData(80, 12, 68)]
    [InlineData(120, 24, 96)]
    [InlineData(120, 60, 80)]
    public void ContinuousAppendsCruiseAndOnlySlowDownWhenTheStreamStops(int interval, int layout, int cruise)
    {
        ScrollTransition slide = new(cruise * 2, 2, true, interval, TimeSpan.FromMilliseconds(layout));
        Assert.Equal(cruise * 2, slide.Start);
        Assert.Equal(cruise * 2 - 32, slide.At(16));
        Assert.Equal(cruise * 2 - 64, slide.At(32));
        Assert.Equal(40, slide.At(cruise - 20));
        Assert.Equal(10, slide.At(cruise));
        Assert.Equal(0, slide.At(cruise + 20));
    }
}
