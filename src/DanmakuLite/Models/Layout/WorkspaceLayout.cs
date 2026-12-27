using System.Collections;

namespace DanmakuLite.Models.Layout;

internal sealed record WorkspaceLayout(PaneNode Root, FloatingPane[] Floating)
{
    public bool Equals(WorkspaceLayout? other) =>
        ReferenceEquals(this, other)
        || other is not null
        && Root == other.Root
        && StructuralComparisons.StructuralEqualityComparer.Equals(Floating, other.Floating);

    public override int GetHashCode() =>
        HashCode.Combine(Root, StructuralComparisons.StructuralEqualityComparer.GetHashCode(Floating));

    public static WorkspaceLayout Create(ChatLayout settings, int columns)
    {
        ArgumentNullException.ThrowIfNull(settings);
        FeedGroup[] slots = new FeedGroup[Math.Clamp(columns, 1, 3)];
        void Add(int column, FeedGroup group) => slots[Math.Clamp(column, 1, slots.Length) - 1] |= group;
        Add(settings.Chat, FeedGroup.Chat);
        Add(settings.Gift, FeedGroup.Gift);
        Add(settings.SuperChat, FeedGroup.SuperChat);
        Add(settings.Guard, FeedGroup.Guard);
        Add(settings.Entrance, FeedGroup.Entrance);
        Add(settings.Interaction, FeedGroup.Interaction | FeedGroup.Activity | FeedGroup.Room);
        foreach (EventGroup item in settings.Groups)
        {
            Add(settings.Interaction, item.Id);
        }

        FeedGroup[] active = slots.Where(groups => groups != FeedGroup.None).ToArray();
        PaneNode root = new(active[^1]);
        for (int i = active.Length - 2; i >= 0; i--)
        {
            root = new PaneNode(FeedGroup.None, new PaneNode(active[i]), root, Ratio: 1d / (active.Length - i));
        }

        return new WorkspaceLayout(root, []);
    }

    public bool IsValid() => IsValid(null);

    internal bool IsValid(FeedGroup? expectedCustom) => Validate(Root, Floating, expectedCustom);

    // 反序列化输入可能包含显式 null，验证通过后才按正常布局使用。
    private static bool Validate(PaneNode? root, FloatingPane?[]? floating, FeedGroup? expectedCustom)
    {
        FeedGroup seen = FeedGroup.None;
        bool Add(FeedGroup groups)
        {
            if (groups == FeedGroup.None || (seen & groups) != 0)
            {
                return false;
            }

            if ((groups & ~FeedGroup.Messages) != 0 && groups is not (FeedGroup.Captions or FeedGroup.Rank))
            {
                return false;
            }

            seen |= groups;
            return true;
        }

        bool Visit(PaneNode? node, int depth)
        {
            // 每个消息分类和工具最多独占一个叶节点。
            if (node == null
                || depth >= System.Numerics.BitOperations.PopCount((uint)(FeedGroup.Messages | FeedGroup.Tools))
                || node.Ratio is not (> 0 and < 1))
            {
                return false;
            }

            if (node.Groups != FeedGroup.None)
            {
                return node.First == null && node.Second == null && Add(node.Groups);
            }

            return Visit(node.First, depth + 1) && Visit(node.Second, depth + 1);
        }

        if (floating == null || !Visit(root, 0) || (seen & FeedGroup.All) == 0)
        {
            return false;
        }

        foreach (FloatingPane? pane in floating)
        {
            if (pane == null || !pane.HasValidBounds() || !Add(pane.Groups))
            {
                return false;
            }
        }
        // 持久化的自定义组与面板必须一一对应，停靠和浮动的组都参与检查。
        if (expectedCustom != null && (seen & FeedGroup.Custom) != expectedCustom)
        {
            return false;
        }

        return (seen & FeedGroup.All) == FeedGroup.All;
    }

    internal bool Contains(FeedGroup group) =>
        Root.Find(group) != null || Floating.Any(p => p.Groups.HasFlag(group));

    internal WorkspaceLayout WithGroup(FeedGroup id)
    {
        if ((id & FeedGroup.Custom) == 0 || Contains(id))
        {
            return this;
        }

        PaneNode leaf = Root;
        while (leaf.First != null)
        {
            (PaneNode? first, PaneNode? second) = leaf.Branches();
            leaf = second.HasAny(FeedGroup.All) ? second : first;
        }
        return this with { Root = Root.Replace(leaf, new PaneNode(leaf.Groups | id)) };
    }

    internal WorkspaceLayout WithoutGroup(FeedGroup id) =>
        (id & FeedGroup.Custom) != 0 ? Detach(id) ?? this : this;

    internal WorkspaceLayout AddTool(FeedGroup group, bool below)
    {
        if (group is not (FeedGroup.Captions or FeedGroup.Rank) || Contains(group))
        {
            return this;
        }

        return this with { Root = new PaneNode(FeedGroup.None, Root, new PaneNode(group), below, below ? .62 : .7) };
    }

    internal WorkspaceLayout RemoveTool(FeedGroup group) =>
        group is FeedGroup.Captions or FeedGroup.Rank ? Detach(group) ?? this : this;

    // 如果所有可见分类都在浮窗中，临时把第一个可见浮窗停靠回主窗。
    // 不将临时停靠写入设置，除非用户在此布局上继续拖放。
    internal WorkspaceLayout WithVisibleRoot(FeedGroup available)
    {
        if (Floating.Length == 0 || Root.HasAny(available))
        {
            return this;
        }

        FloatingPane? window = Floating.FirstOrDefault(pane => (pane.Groups & available) != 0);
        if (window == null)
        {
            return this;
        }

        PaneNode leaf = Root;
        while (leaf.First != null)
        {
            leaf = leaf.First;
        }

        FeedGroup source = window.Groups & available;
        return Dock(source, leaf.Groups, ((source | leaf.Groups) & FeedGroup.Tools) == 0
            ? DockPosition.Center : DockPosition.Right);
    }

    public WorkspaceLayout Dock(FeedGroup source, FeedGroup target, DockPosition position)
    {
        if (!IsValid() || source == FeedGroup.None || target == FeedGroup.None || !Enum.IsDefined(position))
        {
            return this;
        }

        PaneNode? leaf = Root.Find(target);
        // 工具面板拥有自己的内容，允许边缘拆分和浮动，不能混入滚动消息流。
        if (((source | target) & FeedGroup.Tools) != 0 && (leaf == null || position == DockPosition.Center))
        {
            return this;
        }

        if (leaf == null)
        {
            // 浮窗只合并，不再创建嵌套分割。
            FloatingPane? pane = Floating.FirstOrDefault(p => p.Groups.HasFlag(target));
            if (pane == null || pane.Groups.HasFlag(source) || DetachForFloating(source) is not { } remaining)
            {
                return this;
            }

            return remaining with
            {
                Floating = remaining.Floating.Select(p => ReferenceEquals(p, pane)
                    ? p with { Groups = p.Groups | source } : p).ToArray()
            };
        }

        // 同一叶片内也可以拖出某一类，原位置只保留其余分类。
        bool same = leaf.Groups.HasFlag(source);
        if (same && (position == DockPosition.Center || leaf.Groups == source))
        {
            return this;
        }

        WorkspaceLayout? layout = same ? this : Detach(source);
        if (layout == null)
        {
            return this;
        }

        PaneNode moved = new(source);
        PaneNode other = same ? new PaneNode(leaf.Groups & ~source) : leaf;
        PaneNode destination = position switch
        {
            DockPosition.Left => new PaneNode(FeedGroup.None, moved, other),
            DockPosition.Right => new PaneNode(FeedGroup.None, other, moved),
            DockPosition.Top => new PaneNode(FeedGroup.None, moved, other, Vertical: true),
            DockPosition.Bottom => new PaneNode(FeedGroup.None, other, moved, Vertical: true),
            _ => new PaneNode(other.Groups | source)
        };
        return layout with { Root = layout.Root.Replace(leaf, destination) };
    }

    public WorkspaceLayout Float(FeedGroup source, double left, double top)
    {
        if (!IsValid() || source == FeedGroup.None)
        {
            return this;
        }

        FloatingPane? existing = Floating.FirstOrDefault(p => p.Groups == source);
        FloatingPane pane = existing == null
            ? new FloatingPane(source, left, top)
            : existing with { Left = left, Top = top };
        if (pane == existing || !pane.HasValidBounds())
        {
            return this;
        }

        if (existing != null)
        {
            return this with { Floating = Floating.Select(p => ReferenceEquals(p, existing) ? pane : p).ToArray() };
        }

        if (DetachForFloating(source) is not { } remaining)
        {
            return this;
        }

        if (Root.Find(source) is { } leaf)
        {
            pane = pane with { ReturnTo = leaf.Groups & ~source };
        }

        return remaining with { Floating = [.. remaining.Floating, pane] };
    }

    public WorkspaceLayout Resize(PaneNode branch, double ratio)
    {
        if (!IsValid() || branch is not { Groups: FeedGroup.None } || !double.IsFinite(ratio))
        {
            return this;
        }

        ratio = Math.Clamp(ratio, 0.1, 0.9);
        if (branch.Ratio.Equals(ratio))
        {
            return this;
        }

        PaneNode root = Root.Replace(branch, branch with { Ratio = ratio });
        return ReferenceEquals(root, Root) ? this : this with { Root = root };
    }

    private WorkspaceLayout? DetachForFloating(FeedGroup source)
    {
        // 新建浮窗和拖入已有浮窗都必须在主窗口保留至少一个内置消息分类。
        WorkspaceLayout? remaining = Detach(source);
        return remaining?.Root.HasAny(FeedGroup.All) == true ? remaining : null;
    }

    private WorkspaceLayout? Detach(FeedGroup source)
    {
        if (Root.Find(source) is { } leaf)
        {
            FeedGroup rest = leaf.Groups & ~source;
            PaneNode? root = rest == FeedGroup.None
                ? Root.Remove(leaf)
                : Root.Replace(leaf, new PaneNode(rest));
            return root == null ? null : this with { Root = root };
        }
        FloatingPane? pane = Floating.FirstOrDefault(p => p.Groups.HasFlag(source));
        if (pane == null)
        {
            return null;
        }

        return this with
        {
            Floating = Floating.Where(p => p.Groups != source).Select(p => ReferenceEquals(p, pane)
                ? p with { Groups = p.Groups & ~source } : p).ToArray()
        };
    }
}
