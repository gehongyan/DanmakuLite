namespace DanmakuLite.Bilibili.Messages.Timeline;

// 与最近消息共用 TimelineEntry。由 MessageTimeline 在同一把锁内操作。
internal sealed class RetainedMessages
{
    private const int Capacity = 1_000;
    private readonly SortedDictionary<long, TimelineEntry> _pending = [];
    private readonly Dictionary<string, TimelineEntry> _byId = new(StringComparer.Ordinal);
    private HashSet<LiveEventKind> _events = [];

    internal bool Configure(IEnumerable<LiveEventKind> events, IEnumerable<TimelineEntry> recent)
    {
        HashSet<LiveEventKind> enabled = events.Where(kind => kind is LiveEventKind.Gift or LiveEventKind.SuperChat
            or LiveEventKind.Guard or LiveEventKind.GuardRenew).ToHashSet();
        if (_events.SetEquals(enabled))
        {
            return false;
        }

        _events = enabled;
        foreach (TimelineEntry entry in recent)
        {
            if (Enabled(entry.Message))
            {
                Add(entry);
            }
        }

        return true;
    }

    internal bool Enabled(LiveMessage message) =>
        _events.Count != 0 && message.Category is { } kind && _events.Contains(kind);

    internal TimelineEntry? Find(string id) => _byId.Count == 0 ? null : _byId.GetValueOrDefault(id);

    internal bool HasPending => _events.Count != 0 && _pending.Count != 0;

    internal IEnumerable<TimelineEntry> WithRecent(LinkedList<TimelineEntry> recent) =>
        HasPending ? Merge(recent) : recent;

    private IEnumerable<TimelineEntry> Merge(LinkedList<TimelineEntry> recent)
    {
        // 分类回看可能让不连续的旧记录仍在列表中。以序号双路合并，补回中间被淘汰的未读。
        LinkedListNode<TimelineEntry>? node = recent.First;
        foreach ((long sequence, TimelineEntry entry) in _pending)
        {
            while (node != null && node.Value.Sequence < sequence)
            {
                yield return node.Value;
                node = node.Next;
            }
            if (node?.Value.Sequence != sequence && Enabled(entry.Message))
            {
                yield return entry;
            }
        }
        while (node != null)
        {
            yield return node.Value;
            node = node.Next;
        }
    }

    internal void Add(TimelineEntry entry)
    {
        entry.WasRetained = true;
        // 购买通知可能在切换预设后才被订正为续费。保留曾经对该订单生效的续费保护。
        if (entry.Message.Event == LiveEventKind.Guard && _events.Contains(LiveEventKind.GuardRenew))
        {
            entry.RetainIfRenewed = true;
        }

        if (entry.IsMarkedRead)
        {
            return;
        }

        if (entry.Message.Id is { Length: > 0 } key && _byId.ContainsKey(key))
        {
            return;
        }

        if (!_pending.TryAdd(entry.Sequence, entry))
        {
            return;
        }

        if (entry.Message.Id is { Length: > 0 } id)
        {
            _byId.Add(id, entry);
        }

        if (_pending.Count > Capacity)
        {
            TimelineEntry oldest = _pending.First().Value;
            Remove(oldest);
            oldest.WasRetained = false;
            oldest.RetainIfRenewed = false;
        }
    }

    internal bool Remove(TimelineEntry entry)
    {
        if (!_pending.TryGetValue(entry.Sequence, out TimelineEntry? found) || !ReferenceEquals(entry, found))
        {
            return false;
        }

        _pending.Remove(entry.Sequence);
        if (entry.Message.Id is { Length: > 0 } id)
        {
            _byId.Remove(id);
        }

        return true;
    }
}
