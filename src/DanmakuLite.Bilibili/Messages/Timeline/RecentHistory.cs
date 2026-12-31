using HistoryNode = System.Collections.Generic.LinkedListNode<DanmakuLite.Bilibili.Messages.TimelineEntry>;

namespace DanmakuLite.Bilibili.Messages.Timeline;

// 全部记录始终是链表末尾连续的 Count 条。更早的行只由单类或组合索引持有，不能挤占全部列表。
internal sealed class RecentHistory
{
    private readonly Dictionary<string, HistoryNode> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, HistoryWindow[]> _routes = [];
    private HistoryCategories? _groups;
    private HistoryWindow[] _windows = [];
    private HistoryNode? _first;

    internal LinkedList<TimelineEntry> Rows { get; } = [];
    internal int Count { get; private set; }
    internal long Evicted { get; private set; }
    private long First => _first?.Value.Sequence ?? long.MaxValue;

    internal HistoryNode? Find(string id) => _ids.GetValueOrDefault(id);

    internal void Configure(int capacity, HistoryCategories? groups, int minimum, ReadOnlySpan<uint> active)
    {
        while (Count > capacity)
        {
            _first = _first!.Next;
            Count--;
            Evicted++;
        }

        _groups = groups;
        _routes.Clear();
        _windows = groups == null ? [] : groups.Limits(capacity, minimum, active)
            .Select(pair => new HistoryWindow(pair.Key, pair.Value)).ToArray();

        // 只在布局、订阅或容量变化时重建索引。先利用现存的行填充新组合，再释放已关闭列表的独占行。
        for (HistoryNode? node = Rows.First; node != null; node = node.Next)
        {
            foreach (HistoryWindow window in Windows(node.Value))
            {
                window.Append(node);
            }
        }

        HistoryNode? older = Rows.First;
        while (older != null && older != _first)
        {
            HistoryNode? next = older.Next;
            if (!Indexed(older))
            {
                Unlink(older);
            }
            older = next;
        }
    }

    internal void CopyRanges(HistoryRanges ranges)
    {
        ranges.Reset(First);
        foreach (HistoryWindow window in _windows)
        {
            if (window.First < First)
            {
                ranges.Set(window.Key, window.First);
            }
        }
    }

    internal bool IsRecent(TimelineEntry entry) => entry.Sequence >= First;

    private HistoryWindow[] Windows(TimelineEntry entry)
    {
        if (_windows.Length == 0)
        {
            return [];
        }
        uint route = _groups!.Route(entry.Message);
        return _routes.TryGetValue(route, out HistoryWindow[]? matches) ? matches : Resolve(route);
    }

    private HistoryWindow[] Resolve(uint route)
    {
        HistoryWindow[] matches = Array.FindAll(_windows, window => (window.Key & route) != 0);
        _routes.Add(route, matches);
        return matches;
    }

    internal bool IsInCategory(TimelineEntry entry)
    {
        foreach (HistoryWindow window in Windows(entry))
        {
            if (_groups!.IsSingle(window.Key) && entry.Sequence >= window.First)
            {
                return true;
            }
        }
        return false;
    }

    private bool Indexed(HistoryNode node)
    {
        foreach (HistoryWindow window in Windows(node.Value))
        {
            if (node.Value.Sequence >= window.First)
            {
                return true;
            }
        }
        return false;
    }

    internal void Remove(HistoryNode node)
    {
        if (IsRecent(node.Value))
        {
            if (_first == node)
            {
                _first = node.Next;
            }
            Count--;
        }
        foreach (HistoryWindow window in Windows(node.Value))
        {
            window.Remove(node);
        }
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

    internal bool Append(TimelineEntry entry, int capacity)
    {
        HistoryNode? reusable = null;
        bool removedNonEntrance = false;
        if (Count == capacity)
        {
            HistoryNode oldest = _first!;
            _first = oldest.Next;
            removedNonEntrance = !oldest.Value.IsEntrance;
            Evicted++;
            if (!Indexed(oldest))
            {
                Unlink(oldest);
                reusable = oldest;
            }
        }
        else
        {
            Count++;
        }

        HistoryNode node;
        if (reusable != null)
        {
            node = reusable;
            node.Value = entry;
            Rows.AddLast(node);
        }
        else
        {
            node = Rows.AddLast(entry);
        }
        _first ??= node;
        foreach (HistoryWindow window in Windows(entry))
        {
            HistoryNode? expired = window.Append(node);
            if (expired != null && !IsRecent(expired.Value))
            {
                removedNonEntrance |= !expired.Value.IsEntrance;
                if (!Indexed(expired))
                {
                    Unlink(expired);
                }
            }
        }

        if (entry.Message.Id is { Length: > 0 } id)
        {
            _ids.Add(id, node);
        }
        return removedNonEntrance;
    }
}
