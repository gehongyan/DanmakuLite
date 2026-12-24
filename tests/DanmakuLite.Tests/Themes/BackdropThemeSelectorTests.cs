using DanmakuLite.Themes;

namespace DanmakuLite.Tests.Themes;

public sealed class BackdropThemeSelectorTests
{
    [Fact]
    public void FirstClearSampleSelectsDarkTextOnBrightBackgroundDespiteOutliers()
    {
        var selector = new BackdropThemeSelector();
        Assert.False(selector.Update([]));
        Assert.False(selector.Update([255, 255]));
        Assert.False(selector.Update([0, 255, 0, 255]));
        Assert.False(selector.IsLight);

        Assert.True(selector.Update([250, 0, 255, 237, 20, 248]));
        Assert.True(selector.IsLight);
        Assert.False(selector.Update([255, 255, 255]));
    }

    [Fact]
    public void ChangingDirectionRequiresTwoConsecutiveSamplesAfterInitialSelection()
    {
        var selector = new BackdropThemeSelector();
        Assert.False(selector.Update([16, 40, 32]));
        Assert.False(selector.Update([255, 255, 255]));
        Assert.False(selector.Update([16, 40, 32]));
        Assert.False(selector.Update([148, 148, 148]));
        Assert.False(selector.IsLight);
        Assert.True(selector.Update([148, 148, 148]));
        Assert.True(selector.IsLight);

        Assert.False(selector.Update([108, 108, 108]));
        Assert.True(selector.IsLight);
        Assert.True(selector.Update([108, 108, 108]));
        Assert.False(selector.IsLight);
    }

    [Fact]
    public void UncertainSamplesKeepTheCurrentThemeAndCancelPendingChanges()
    {
        var selector = new BackdropThemeSelector();
        selector.Update([255, 255, 255]);
        byte[][] uncertain = [[], [0, 0], [0, 255, 0, 255], [109, 128, 147]];
        foreach (var sample in uncertain)
        {
            Assert.False(selector.Update([0, 0, 0]));
            Assert.False(selector.Update(sample));
            Assert.True(selector.IsLight);
        }
        Assert.False(selector.Update([0, 0, 0]));
        Assert.True(selector.IsLight);
    }
}
