namespace DanmakuLite.Models;

// 叶节点显示一组消息。分支按 Ratio 分配给第一块，Vertical 表示上下排列。
internal sealed record PaneNode(FeedGroup Groups, PaneNode? First = null, PaneNode? Second = null,
    bool Vertical = false, double Ratio = 0.5)
{
    internal bool HasAny(FeedGroup groups) =>
        (Groups & groups) != 0 || First?.HasAny(groups) == true || Second?.HasAny(groups) == true;

    // 投影只用于计算实际需要的空间。保留完整树，以便重新开启分类后恢复原位置。
    internal PaneNode? Visible(FeedGroup available)
    {
        if (Groups != FeedGroup.None)
        {
            var visible = Groups & available;
            return visible == FeedGroup.None ? null : visible == Groups ? this : new PaneNode(visible);
        }
        var first = First?.Visible(available);
        var second = Second?.Visible(available);
        if (first == null) return second;
        if (second == null) return first;
        return ReferenceEquals(first, First) && ReferenceEquals(second, Second)
            ? this : this with { First = first, Second = second };
    }

    internal PaneNode? Find(FeedGroup groups)
    {
        if (Groups != FeedGroup.None) return Groups.HasFlag(groups) ? this : null;
        return First?.Find(groups) ?? Second?.Find(groups);
    }

    // 只重建被修改的路径。移走最后一个分类时，另一侧自动填满原分支。
    internal PaneNode? Replace(PaneNode target, PaneNode? replacement)
    {
        if (ReferenceEquals(this, target)) return replacement;
        if (First == null || Second == null) return this;
        var first = First.Replace(target, replacement);
        var second = Second.Replace(target, replacement);
        if (first == null) return second;
        if (second == null) return first;
        return ReferenceEquals(First, first) && ReferenceEquals(Second, second)
            ? this : this with { First = first, Second = second };
    }
}
