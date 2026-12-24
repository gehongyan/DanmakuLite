using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

public sealed class CaptionLayoutTests
{
    [Theory]
    [InlineData(false, false, 54)]
    [InlineData(false, true, 54)]
    [InlineData(true, false, 80)]
    public void StripOnlyReservesASingleLineWhileListening(bool listening, bool failed, int height)
    {
        var layout = new CaptionLayout(true, false, listening, failed);
        Assert.Equal(listening, layout.Visible);
        Assert.True(layout.SingleLine);
        Assert.Equal(height, layout.StripHeight);
    }

    [Fact]
    public void StripKeepsTheLatestWordsOnResizeWithoutBreakingEmoji()
    {
        var strip = new CaptionLayout(true, false, true, false);
        const string phrase = "今天的新消息已经收到，大家好，明天晚上七点见";
        var shortLine = strip.Fit(phrase, 240);
        Assert.StartsWith("…", shortLine);
        Assert.EndsWith("明天晚上七点见", shortLine);
        Assert.Equal(phrase, strip.Fit(phrase, 520));
        Assert.Equal("上句 下句", strip.Fit("上句\r\n下句", 240));
        Assert.Equal("…😀123456789012", strip.Fit("前文😀123456789012", 240));
    }

    [Fact]
    public void FailureIsStillVisibleOutsideTheStrip()
    {
        var normal = new CaptionLayout(false, false, false, true);
        Assert.True(normal.Visible);
        Assert.False(normal.SingleLine);
        Assert.True((normal with { Compact = true }).SingleLine);
    }
}
