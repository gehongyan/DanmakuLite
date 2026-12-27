namespace DanmakuLite.Models.Layout;

// 叶节点显示一组消息。分支按 Ratio 分配给第一块，Vertical 表示上下排列。
internal sealed record PaneNode(FeedGroup Groups, PaneNode? First = null, PaneNode? Second = null,
    bool Vertical = false, double Ratio = 0.5)
{
    internal (PaneNode First, PaneNode Second) Branches() =>
        (First, Second) is ({ } first, { } second)
            ? (first, second)
            : throw new InvalidOperationException("分栏节点需要两个子面板。");

    internal bool HasAny(FeedGroup groups) =>
        (Groups & groups) != 0 || First?.HasAny(groups) == true || Second?.HasAny(groups) == true;

    internal PaneNode? Find(FeedGroup groups)
    {
        if (Groups != FeedGroup.None)
        {
            return Groups.HasFlag(groups) ? this : null;
        }

        return First?.Find(groups) ?? Second?.Find(groups);
    }

    // 只重建被修改的路径。移走最后一个分类时，另一侧自动填满原分支。
    internal PaneNode Replace(PaneNode target, PaneNode replacement) =>
        Change(target, replacement) ?? throw new InvalidOperationException("替换面板时不能移除整棵布局树。");

    internal PaneNode? Remove(PaneNode target) => Change(target, null);

    private PaneNode? Change(PaneNode target, PaneNode? replacement)
    {
        if (ReferenceEquals(this, target))
        {
            return replacement;
        }

        if (First == null || Second == null)
        {
            return this;
        }

        PaneNode? first = First.Change(target, replacement);
        PaneNode? second = Second.Change(target, replacement);
        if (first == null)
        {
            return second;
        }

        if (second == null)
        {
            return first;
        }

        return ReferenceEquals(First, first) && ReferenceEquals(Second, second)
            ? this : this with { First = first, Second = second };
    }
}
