using HistoryNode = System.Collections.Generic.LinkedListNode<DanmakuLite.Bilibili.Messages.TimelineEntry>;

namespace DanmakuLite.Bilibili.Messages.Timeline;

// 一份按时间排列的历史。分类链表只索引原节点，满载时检查各类队首，无需扫描整个窗口。
internal sealed class RecentHistory
{
    private readonly Dictionary<string, HistoryNode> _ids = new(StringComparer.Ordinal);
    private HistoryCategories? _groups;
    private LinkedList<HistoryNode>[] _categories = [];
    private int _minimum;

    internal LinkedList<TimelineEntry> Rows { get; } = [];
    internal long Evicted { get; private set; }

    internal HistoryNode? Find(string id) => _ids.GetValueOrDefault(id);

    internal void Configure(int capacity, HistoryCategories? groups, int minimum)
    {
        _minimum = groups == null ? 0 : Math.Min(minimum, capacity / groups.Count);
        if (_minimum == 0)
        {
            groups = null;
        }
        if (groups != _groups)
        {
            _groups = groups;
            _categories = new LinkedList<HistoryNode>[groups?.Count ?? 0];
            for (int i = 0; i < _categories.Length; i++)
            {
                _categories[i] = [];
            }

            if (groups != null)
            {
                for (HistoryNode? node = Rows.First; node != null; node = node.Next)
                {
                    _categories[groups.Index(node.Value.Message)].AddLast(node);
                }
            }
        }

        while (Rows.Count > capacity)
        {
            Evict(null);
        }
    }

    internal void Remove(HistoryNode node)
    {
        Category(node.Value)?.Remove(node);
        Unlink(node);
    }

    private void Unlink(HistoryNode node)
    {
        if (node.Value.Message.Id is { Length: > 0 } id)
        {
            _ids.Remove(id);
        }
        Rows.Remove(node);
    }

    private LinkedList<HistoryNode>? Category(TimelineEntry entry) =>
        _groups == null ? null : _categories[_groups.Index(entry.Message)];

    internal bool Append(TimelineEntry entry, int capacity)
    {
        LinkedList<HistoryNode>? incoming = Category(entry);
        HistoryNode node;
        bool removedNonEntrance = false;
        if (Rows.Count == capacity)
        {
            node = Evict(incoming);
            removedNonEntrance = !node.Value.IsEntrance;
            node.Value = entry;
            Rows.AddLast(node);
        }
        else
        {
            node = Rows.AddLast(entry);
            incoming?.AddLast(node);
        }

        if (entry.Message.Id is { Length: > 0 } id)
        {
            _ids.Add(id, node);
        }
        return removedNonEntrance;
    }

    private HistoryNode Evict(LinkedList<HistoryNode>? incoming)
    {
        HistoryNode oldest = Rows.First!;
        if (_groups != null)
        {
            LinkedList<HistoryNode>? source = null;
            foreach (LinkedList<HistoryNode> group in _categories)
            {
                // 同类新消息可以顶掉最老的一条。空闲名额由其他分类借用，按全局时间收回。
                if (group.Count > _minimum || group == incoming && group.Count == _minimum)
                {
                    if (source == null || group.First!.Value.Value.Sequence < oldest.Value.Sequence)
                    {
                        source = group;
                        oldest = group.First!.Value;
                    }
                }
            }

            // 保底总和不超过容量，缩容或加入新记录时必然存在可淘汰的队首。
            LinkedListNode<HistoryNode> index = source!.First!;
            source.RemoveFirst();
            incoming?.AddLast(index);
        }

        Unlink(oldest);
        Evicted++;
        return oldest;
    }
}
