using System.Numerics;

namespace DanmakuLite.Models.Layout;

// 只根据可用空间和订阅做布局决策，不在窗口连续缩放时构造临时面板树。
internal readonly record struct WorkspaceViewport(double Width, double Height, FeedGroup Available)
{
    internal const double Divider = 6;
    private const double PaneWidth = 244;
    private const double PaneHeight = 100;
    private const double ResizeMargin = 16;

    internal WorkspaceMode? PreviewFrom { get; init; }
    internal bool CanSplit => HasWidth(560, PreviewFrom != WorkspaceMode.Single) && Height >= PaneHeight;

    private bool HasWidth(double minimum, bool active)
    {
        if (PreviewFrom == null)
        {
            return Width >= minimum;
        }

        // 预览时按当前栏数分别判断展开和收起。跨过多个分界点时也能先显示已经放得下的栏。
        return active ? Width > minimum - ResizeMargin : Width >= minimum + ResizeMargin;
    }

    internal WorkspaceMode Select(int columns, WorkspaceLayout? saved, bool single, bool hasOwner)
    {
        bool oneCategory = (Available & ~FeedGroup.All) == 0 && BitOperations.IsPow2((uint)Available);
        if (single || !CanSplit || columns < 2 || Available == FeedGroup.None || oneCategory)
        {
            return WorkspaceMode.Single;
        }

        if (saved != null && Fits(saved) && (hasOwner || !HasFloatingPanels(saved)))
        {
            return WorkspaceMode.Saved;
        }

        if ((Available & FeedGroup.Messages) == 0)
        {
            return WorkspaceMode.Single;
        }

        return columns >= 3 && HasWidth(840, PreviewFrom == WorkspaceMode.ThreeColumns)
            ? WorkspaceMode.ThreeColumns : WorkspaceMode.TwoColumns;
    }

    internal bool Fits(WorkspaceLayout layout, FeedGroup extra = FeedGroup.None)
    {
        PaneSize required = Minimum(layout.Root, Available | extra);
        return !required.IsEmpty && HasWidth(required.Width, PreviewFrom == WorkspaceMode.Saved)
            && Height >= required.Height;
    }

    private bool HasFloatingPanels(WorkspaceLayout layout)
    {
        foreach (FloatingPane pane in layout.Floating)
        {
            if ((pane.Groups & Available) != 0)
            {
                return true;
            }
        }

        return false;
    }

    internal static PaneSize Minimum(PaneNode node, FeedGroup available)
    {
        if (node.Groups != FeedGroup.None)
        {
            return (node.Groups & available) == 0 ? PaneSize.Empty : new PaneSize(PaneWidth, PaneHeight);
        }

        (PaneNode? firstNode, PaneNode? secondNode) = node.Branches();
        PaneSize first = Minimum(firstNode, available);
        PaneSize second = Minimum(secondNode, available);
        if (first.IsEmpty)
        {
            return second;
        }

        if (second.IsEmpty)
        {
            return first;
        }

        return node.Vertical
            ? new PaneSize(Math.Max(first.Width, second.Width), first.Height + Divider + second.Height)
            : new PaneSize(first.Width + Divider + second.Width, Math.Max(first.Height, second.Height));
    }
}
