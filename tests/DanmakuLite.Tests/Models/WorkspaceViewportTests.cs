using DanmakuLite.Models.Layout;
using System.Windows;
using DanmakuLite.Models;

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
    public void HiddenLeavesAndTheirDividersDoNotReserveAnySpace()
    {
        WorkspaceLayout saved = WorkspaceLayout.Create(new(), 3).AddTool(FeedGroup.Captions, below: true);
        FeedGroup shown = FeedGroup.Chat | FeedGroup.Gift;
        WorkspaceViewport viewport = new(560, 100, shown);

        Assert.Equal(new Size(494, 100), WorkspaceViewport.Minimum(saved.Root, shown));
        Assert.Equal(new Size(744, 206), WorkspaceViewport.Minimum(saved.Root, FeedGroup.All | FeedGroup.Captions));
        Assert.Equal(Size.Empty, WorkspaceViewport.Minimum(saved.Root, FeedGroup.Rank));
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
