using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models.Layout;

namespace DanmakuLite.Tests.Models;

public sealed class WorkspaceLayoutTests
{
    private const FeedGroup Support = FeedGroup.Gift | FeedGroup.SuperChat | FeedGroup.Guard;
    private const FeedGroup Activity = FeedGroup.Entrance | FeedGroup.Interaction | FeedGroup.Activity | FeedGroup.Room;
    private static readonly ChatLayout Settings = new()
    {
        Chat = 1,
        Gift = 2,
        SuperChat = 2,
        Guard = 2,
        Entrance = 3,
        Interaction = 3
    };

    [Fact]
    public void LayoutEqualityComparesOrderedEventsAndFloatingPaneBoundsAfterReload()
    {
        FeedGroup custom = EventGroup.NextId([]);
        EventGroup group = new(custom, "感谢", [LiveEventKind.Gift, LiveEventKind.SuperChat]);
        FloatingPane window = new(custom, 120, 320);
        WorkspaceLayout workspace = new(new PaneNode(FeedGroup.All), [window]);
        ChatLayout layout = new() { Groups = [group], Workspace = workspace };

        string json = JsonSerializer.Serialize(layout);
        ChatLayout? restored = JsonSerializer.Deserialize<ChatLayout>(json);

        Assert.NotNull(restored);
        Assert.Equal(layout, restored);
        Assert.Equal(layout.GetHashCode(), restored.GetHashCode());
        Assert.NotEqual(layout, restored with { Columns = 3 });
        Assert.NotEqual(layout, restored.SaveGroup(group with { KeepOriginal = false }));
        Assert.NotEqual(layout, restored.SaveGroup(group with
        {
            Events =
        [
            LiveEventKind.SuperChat,
            LiveEventKind.Gift
        ]
        }));
        Assert.NotEqual(layout, restored with
        {
            Workspace = workspace with { Floating = [window with { Left = 121 }] }
        });
    }

    [Fact]
    public void PresetColumnsAreEquallyWideAndSkipUnusedSlots()
    {
        WorkspaceLayout one = WorkspaceLayout.Create(Settings, 1);
        WorkspaceLayout two = WorkspaceLayout.Create(Settings, 2);
        WorkspaceLayout three = WorkspaceLayout.Create(Settings, 3);
        Assert.Equal(new PaneNode(FeedGroup.All), one.Root);
        Assert.Equal(new PaneNode(FeedGroup.None, new(FeedGroup.Chat), new(Support | Activity)), two.Root);
        Assert.Equal(new PaneNode(FeedGroup.None, new(FeedGroup.Chat),
            new(FeedGroup.None, new(Support), new(Activity)), Ratio: 1d / 3), three.Root);
        ChatLayout gap = Settings with { Chat = 0, Gift = 3, SuperChat = 4, Guard = 3 };
        Assert.Equal(two.Root, WorkspaceLayout.Create(gap, 3).Root);
        Assert.Equal(one.Root, WorkspaceLayout.Create(Settings, -1).Root);
        Assert.Equal(three.Root, WorkspaceLayout.Create(Settings, 4).Root);
        Assert.All(new[] { one, two, three }, layout =>
        {
            Assert.True(layout.IsValid());
            Assert.Empty(layout.Floating);
        });
    }

    [Fact]
    public void DraggingInsideOnePaneSplitsInEachDirectionAndMergingRestoresIt()
    {
        WorkspaceLayout layout = WorkspaceLayout.Create(Settings, 1);
        foreach (DockPosition position in new[]
        {
            DockPosition.Left,
            DockPosition.Right,
            DockPosition.Top,
            DockPosition.Bottom
        })
        {
            WorkspaceLayout split = layout.Dock(FeedGroup.Gift, FeedGroup.All, position);
            Assert.True(split.IsValid());
            Assert.Equal(position is DockPosition.Top or DockPosition.Bottom, split.Root.Vertical);
            bool before = position is DockPosition.Left or DockPosition.Top;
            Assert.Equal(FeedGroup.Gift, (before ? split.Root.First : split.Root.Second)?.Groups);
            Assert.Equal(FeedGroup.All & ~FeedGroup.Gift, (before ? split.Root.Second : split.Root.First)?.Groups);
            WorkspaceLayout merged = split.Dock(FeedGroup.Gift, FeedGroup.Chat, DockPosition.Center);
            Assert.Equal(layout.Root, merged.Root);
        }
        Assert.Equal(FeedGroup.All, layout.Root.Groups);
    }

    [Fact]
    public void MovingAPaneCollapsesItsOldBranchAndLeavesOtherNodesIntact()
    {
        WorkspaceLayout layout = WorkspaceLayout.Create(Settings, 3);
        WorkspaceLayout moved = layout.Dock(Support, FeedGroup.Chat, DockPosition.Bottom);
        Assert.True(moved.IsValid());
        Assert.Equal(layout.Root.Ratio, moved.Root.Ratio);
        Assert.NotNull(layout.Root.Second);
        Assert.Same(layout.Root.Second.Second, moved.Root.Second);
        Assert.Equal(new PaneNode(FeedGroup.None, new(FeedGroup.Chat), new(Support), Vertical: true), moved.Root.First);
        WorkspaceLayout partial = moved.Dock(FeedGroup.Gift, FeedGroup.Entrance, DockPosition.Center);
        Assert.True(partial.IsValid());
        Assert.Equal(FeedGroup.Guard | FeedGroup.SuperChat, partial.Root.First?.Second?.Groups);
        Assert.Equal(Activity | FeedGroup.Gift, partial.Root.Second?.Groups);
        Assert.Equal(Support, moved.Root.First?.Second?.Groups);
    }

    [Fact]
    public void FloatingPanesCanSplitMergeAndDockWithoutEmptyingTheMainArea()
    {
        WorkspaceLayout layout = WorkspaceLayout.Create(Settings, 3).Float(Support, -480, 100)
            .Float(Activity, 240, -320);
        Assert.True(layout.IsValid());
        Assert.Equal(new PaneNode(FeedGroup.Chat), layout.Root);
        Assert.Equal([Support, Activity], layout.Floating.Select(pane => pane.Groups));
        Assert.Same(layout, layout.Float(FeedGroup.Chat, 10, 20));
        Assert.Same(layout, layout.Dock(FeedGroup.Chat, Activity, DockPosition.Center));
        WorkspaceLayout separate = layout.Float(FeedGroup.Gift, -100, -200);
        Assert.True(separate.IsValid());
        Assert.Equal([FeedGroup.SuperChat | FeedGroup.Guard, Activity, FeedGroup.Gift],
            separate.Floating.Select(pane => pane.Groups));
        WorkspaceLayout merged = separate.Dock(FeedGroup.Gift, FeedGroup.Entrance, DockPosition.Right);
        Assert.True(merged.IsValid());
        Assert.Equal(new FloatingPane(Activity | FeedGroup.Gift, 240, -320), merged.Floating[1]);
        WorkspaceLayout docked = merged.Dock(FeedGroup.Entrance, FeedGroup.Chat, DockPosition.Top);
        Assert.True(docked.IsValid());
        Assert.Equal((Activity & ~FeedGroup.Entrance) | FeedGroup.Gift, docked.Floating[1].Groups);
        Assert.Equal(
            new PaneNode(FeedGroup.None, new(FeedGroup.Entrance), new(FeedGroup.Chat), Vertical: true),
            docked.Root);
        WorkspaceLayout back = docked.Dock(FeedGroup.Chat, FeedGroup.Guard, DockPosition.Left);
        Assert.True(back.IsValid());
        Assert.Equal(FeedGroup.Entrance, back.Root.Groups);
        Assert.Equal(FeedGroup.SuperChat | FeedGroup.Guard | FeedGroup.Chat, back.Floating[0].Groups);
    }

    [Fact]
    public void DockingIntoAFloatingWindowCannotLeaveOnlyToolsInTheMainWindow()
    {
        WorkspaceLayout layout = WorkspaceLayout.Create(Settings, 3)
            .Float(Support, -480, 100)
            .Float(Activity, 240, -320)
            .AddTool(FeedGroup.Captions, below: true);

        WorkspaceLayout changed = layout.Dock(FeedGroup.Chat, Activity, DockPosition.Center);

        Assert.True(changed.IsValid());
        Assert.Same(layout, changed);
    }

    [Fact]
    public void MovingAWindowPreservesItsSizeAndTheWholeLayoutRoundTrips()
    {
        WorkspaceLayout layout = new(new PaneNode(FeedGroup.None, new(FeedGroup.Chat), new(Support), true, 0.7),
            [new FloatingPane(Activity, 10, 20, 500, 350)]);
        WorkspaceLayout moved = layout.Float(Activity, -125, -275);
        Assert.Equal(new FloatingPane(Activity, -125, -275, 500, 350), Assert.Single(moved.Floating));
        Assert.Equal(10, layout.Floating[0].Left);
        string json = JsonSerializer.Serialize(Settings with { Workspace = moved });
        ChatLayout? saved = JsonSerializer.Deserialize<ChatLayout>(json);
        Assert.NotNull(saved?.Workspace);
        WorkspaceLayout restored = saved.Workspace;
        Assert.True(restored.IsValid());
        Assert.Equal(moved.Root, restored.Root);
        Assert.Equal(moved.Floating, restored.Floating);
    }

    [Fact]
    public void ResizeOnlyTouchesTheReferencedBranchAndRejectsStaleNodes()
    {
        WorkspaceLayout layout = WorkspaceLayout.Create(Settings, 3);
        PaneNode? branch = layout.Root.Second;
        Assert.NotNull(branch);
        WorkspaceLayout resized = layout.Resize(branch, 0.65);
        Assert.True(resized.IsValid());
        Assert.NotNull(resized.Root.Second);
        Assert.Equal(0.65, resized.Root.Second.Ratio);
        Assert.Same(layout.Root.First, resized.Root.First);
        Assert.Equal(layout.Root.Ratio, resized.Root.Ratio);
        Assert.Same(resized, resized.Resize(branch, 0.6));
        Assert.Same(layout, layout.Resize(branch with { }, 0.3));
        Assert.NotNull(layout.Root.First);
        Assert.Same(layout, layout.Resize(layout.Root.First, 0.3));
        Assert.Same(layout, layout.Resize(branch, double.NaN));
        Assert.Equal(0.1, layout.Resize(branch, -1).Root.Second?.Ratio);
        Assert.Equal(0.9, layout.Resize(branch, 2).Root.Second?.Ratio);
    }

    [Fact]
    public void InvalidOrAmbiguousMovesLeaveTheWorkspaceUnchanged()
    {
        WorkspaceLayout layout = WorkspaceLayout.Create(Settings, 3);
        Assert.Same(layout, layout.Float(FeedGroup.None, 10, 20));
        Assert.Same(layout, layout.Float(Support, double.NaN, 20));
        Assert.Same(layout, layout.Float(Support | Activity, 10, 20));
        Assert.Same(layout, layout.Dock(FeedGroup.None, Support, DockPosition.Right));
        Assert.Same(layout, layout.Dock(Support, (FeedGroup)(1 << 30), DockPosition.Center));
        Assert.Same(layout, layout.Dock(Support, Activity, (DockPosition)99));
        Assert.Same(layout, layout.Dock(Support | Activity, FeedGroup.Chat, DockPosition.Left));
        Assert.Same(layout, layout.Dock(FeedGroup.Chat, Support | Activity, DockPosition.Bottom));
        Assert.Same(layout, layout.Dock(Support, Support, DockPosition.Bottom));
        Assert.Same(layout, layout.Dock(FeedGroup.Gift, Support, DockPosition.Center));
    }

    [Fact]
    public void MalformedSavedLayoutsAreRejectedBeforeChangingThem()
    {
        WorkspaceLayout layout = WorkspaceLayout.Create(Settings, 2);
        FloatingPane window = new(FeedGroup.Chat, 10, 10);
        WorkspaceLayout floating = new(new PaneNode(Support | Activity), [window]);
        WorkspaceLayout[] invalid =
        [
            layout with { Root = null! },
            layout with { Floating = null! },
            layout with { Root = new PaneNode(FeedGroup.None) },
            layout with { Root = new PaneNode(FeedGroup.Chat) },
            layout with { Root = new PaneNode((FeedGroup)127) },
            layout with { Root = layout.Root with { Groups = FeedGroup.Chat } },
            layout with { Root = layout.Root with { First = null } },
            layout with { Root = layout.Root with { First = new(FeedGroup.All) } },
            layout with { Root = layout.Root with { Ratio = double.NaN } },
            layout with { Root = layout.Root with { Ratio = 1 } },
            layout with { Floating = [window] },
            floating with { Floating = [null!] },
            floating with { Floating = [window, window] },
            floating with { Floating = [window with { Top = double.NegativeInfinity }] },
            floating with { Floating = [window with { Width = 0 }] },
            floating with { Floating = [window with { Height = double.NaN }] }
        ];
        Assert.All(invalid, item =>
        {
            Assert.False(item.IsValid());
            Assert.Same(item, item.Float(FeedGroup.Gift, 10, 10));
            Assert.Same(item, item.Dock(FeedGroup.Gift, FeedGroup.Chat, DockPosition.Top));
        });
    }
}
