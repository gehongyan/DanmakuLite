using DanmakuLite.Models.Layout;

namespace DanmakuLite.Tests.Models;

public sealed class WorkspaceViewportTests
{
    [Theory]
    [InlineData(559, 200, 1)]
    [InlineData(560, 99, 1)]
    [InlineData(560, 100, 2)]
    [InlineData(839, 200, 2)]
    [InlineData(840, 200, 3)]
    public void SelectsTheLargestPresetThatFits(double width, double height, int count)
    {
        WorkspaceViewport viewport = new(width, height, FeedGroup.All);
        WorkspaceMode expected = count switch
        {
            3 => WorkspaceMode.ThreeColumns,
            2 => WorkspaceMode.TwoColumns,
            _ => WorkspaceMode.Single
        };

        Assert.Equal(expected, viewport.Select(3, null, single: false, hasOwner: false));
        Assert.Equal(WorkspaceMode.Single, viewport.Select(3, null, single: true, hasOwner: true));
    }

    [Fact]
    public void PreviewChangesColumnsOnlyAfterCrossingTheMarginInEitherDirection()
    {
        WorkspaceMode mode = WorkspaceMode.Single;
        void Preview(double width, WorkspaceMode expected)
        {
            WorkspaceViewport viewport = new(width, 460, FeedGroup.All) { PreviewFrom = mode };
            mode = viewport.Select(3, null, single: false, hasOwner: false);
            Assert.Equal(expected, mode);
        }

        Preview(575, WorkspaceMode.Single);
        Preview(576, WorkspaceMode.TwoColumns);
        Preview(855, WorkspaceMode.TwoColumns);
        Preview(856, WorkspaceMode.ThreeColumns);
        Preview(825, WorkspaceMode.ThreeColumns);
        Preview(824, WorkspaceMode.TwoColumns);
        Preview(545, WorkspaceMode.TwoColumns);
        Preview(544, WorkspaceMode.Single);
        Preview(840, WorkspaceMode.TwoColumns);
        Preview(960, WorkspaceMode.ThreeColumns);
        Preview(560, WorkspaceMode.TwoColumns);
        Preview(0, WorkspaceMode.Single);
    }

    [Fact]
    public void SavedLayoutUsesItsVisibleMinimumDuringPreviewAndExactWidthOnRelease()
    {
        WorkspaceLayout layout = WorkspaceLayout.Create(new(), 3).AddTool(FeedGroup.Captions, below: false);
        WorkspaceMode Select(double width, WorkspaceMode? current)
        {
            WorkspaceViewport viewport = new(width, 460, FeedGroup.All) { PreviewFrom = current };
            return viewport.Select(3, layout, single: false, hasOwner: true);
        }

        // 字幕未启用，三块可见面板和两条分隔线至少需要 744 个逻辑像素。
        Assert.Equal(WorkspaceMode.TwoColumns, Select(759, WorkspaceMode.TwoColumns));
        Assert.Equal(WorkspaceMode.Saved, Select(760, WorkspaceMode.TwoColumns));
        Assert.Equal(WorkspaceMode.Saved, Select(729, WorkspaceMode.Saved));
        Assert.Equal(WorkspaceMode.TwoColumns, Select(728, WorkspaceMode.Saved));
        Assert.Equal(WorkspaceMode.Saved, Select(744, null));
        Assert.Equal(WorkspaceMode.TwoColumns, Select(743, null));
    }

    [Fact]
    public void HiddenLeavesAndTheirDividersDoNotReserveAnySpace()
    {
        WorkspaceLayout saved = WorkspaceLayout.Create(new(), 3).AddTool(FeedGroup.Captions, below: true);
        FeedGroup shown = FeedGroup.Chat | FeedGroup.Gift;
        WorkspaceViewport viewport = new(560, 100, shown);

        Assert.Equal(new PaneSize(494, 100), WorkspaceViewport.Minimum(saved.Root, shown));
        Assert.Equal(new PaneSize(744, 206), WorkspaceViewport.Minimum(saved.Root, FeedGroup.All | FeedGroup.Captions));
        Assert.Equal(PaneSize.Empty, WorkspaceViewport.Minimum(saved.Root, FeedGroup.Rank));
        Assert.True(viewport.Fits(saved));
        Assert.False(viewport.Fits(saved, FeedGroup.Captions));
        Assert.Equal(WorkspaceMode.Saved, viewport.Select(3, saved, false, false));
    }

    [Fact]
    public void OnlyVisibleFloatingPanelsNeedAnOwner()
    {
        WorkspaceLayout saved = WorkspaceLayout.Create(new(), 2).Float(FeedGroup.Gift, -80, 20);
        WorkspaceViewport viewport = new(800, 500, FeedGroup.All);

        Assert.Equal(WorkspaceMode.TwoColumns, viewport.Select(2, saved, false, false));
        Assert.Equal(WorkspaceMode.Saved, viewport.Select(2, saved, false, true));

        WorkspaceViewport hidden = viewport with { Available = FeedGroup.All & ~FeedGroup.Gift };
        Assert.Equal(WorkspaceMode.Saved, hidden.Select(2, saved, false, false));
    }
}
