using DanmakuLite.Views.Captions;

namespace DanmakuLite.Tests.Views;

public sealed class CaptionLayoutTests
{
    [Theory]
    [InlineData(false, false, 54)]
    [InlineData(false, true, 54)]
    [InlineData(true, false, 80)]
    public void StripOnlyReservesASingleLineWhileListening(bool listening, bool failed, int height)
    {
        CaptionLayout layout = new(true, false, listening, failed);
        Assert.Equal(listening, layout.Visible);
        Assert.True(layout.SingleLine);
        Assert.Equal(height, layout.StripHeight);
    }

    [Fact]
    public void ExpandedStripAddsRoomForSeveralCaptionsWithoutChangingTheComposerHeight()
    {
        CaptionLayout strip = new(true, false, true, false);
        Assert.Equal(144, strip.ListHeight(80, false, false));
        Assert.Equal(80, strip.StripHeight);
        Assert.Equal(0, (strip with { Listening = false }).ListHeight(224, false, false));
    }

    [Theory]
    [InlineData(160, true, false, false, 117)]
    [InlineData(160, true, true, true, 100)]
    [InlineData(260, false, true, false, 86)]
    [InlineData(260, false, true, true, 44)]
    [InlineData(448, false, false, false, 170)]
    [InlineData(900, false, false, false, 240)]
    public void ExpandedListLeavesRoomForTheComposerAndWindowControls(
        double height, bool compact, bool badge, bool alert, double expected)
    {
        CaptionLayout layout = new(false, compact, true, false);
        Assert.Equal(expected, layout.ListHeight(height, badge, alert));
    }

    [Fact]
    public void HistoryCanExceedTheAutomaticLimitAndStillLeaveSpaceForChat()
    {
        CaptionLayout layout = new(false, false, true, false, 56);
        Assert.Equal(240, layout.ListHeight(900, true, true));
        Assert.Equal(432, layout.ListHeight(900, true, true, 432));
        Assert.Equal(44, layout.ListHeight(364, true, true, 432));
        Assert.Equal(44, layout.ListHeight(900, true, true, 1));
        Assert.Equal(44, CaptionLayout.ResizeHistory(144, -300));
        Assert.Equal(161, CaptionLayout.ResizeHistory(144, 16.8));
    }

    [Fact]
    public void StatisticsAndEntranceRowsDoNotConsumeTheFeedOrComposer()
    {
        CaptionLayout layout = new(false, false, true, false, 56);
        Assert.Equal(364, layout.MinimumHeight(true));
        Assert.Equal(210, layout.MinimumHeight(false));
        Assert.Equal(86, layout.ListHeight(364, true, false));
        Assert.Equal(160, (layout with { ExtraRowsHeight = 0 }).MinimumHeight(false));
    }

    [Fact]
    public void StripKeepsTheLatestWordsOnResizeWithoutBreakingEmoji()
    {
        CaptionLayout strip = new(true, false, true, false);
        const string phrase = "今天的新消息已经收到，大家好，明天晚上七点见";
        string shortLine = strip.Fit(phrase, 240);
        Assert.StartsWith("…", shortLine);
        Assert.EndsWith("明天晚上七点见", shortLine);
        Assert.Equal(phrase, strip.Fit(phrase, 520));
        Assert.Equal("上句 下句", strip.Fit("上句\r\n下句", 240));
        Assert.Equal("…😀123456789012", strip.Fit("前文😀123456789012", 240));
    }

    [Fact]
    public void FailureIsStillVisibleOutsideTheStrip()
    {
        CaptionLayout normal = new(false, false, false, true);
        Assert.True(normal.Visible);
        Assert.False(normal.SingleLine);
        Assert.True((normal with { Compact = true }).SingleLine);
    }
}
