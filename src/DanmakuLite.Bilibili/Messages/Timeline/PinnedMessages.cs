namespace DanmakuLite.Bilibili.Messages.Timeline;

internal sealed class PinnedMessages
{
    // 按时间线序号存放，便于和回看记录线性合并。展示顺序另用 PinOrder。
    private readonly SortedList<long, TimelineEntry> _entries = [];
    private readonly Dictionary<string, TimelineEntry> _byId = new(StringComparer.Ordinal);
    private long _order;

    internal bool Any => _entries.Count > 0;

    internal IEnumerable<TimelineEntry> Entries => _entries.Values;

    internal TimelineEntry? Find(string id) => _byId.GetValueOrDefault(id);

    internal TimelineEntry? Find(long sequence) => _entries.GetValueOrDefault(sequence);

    internal bool TryAdd(TimelineEntry entry)
    {
        if (_entries.Count >= MessageTimeline.PinLimit)
        {
            return false;
        }

        Restore(entry, ++_order);
        return true;
    }

    internal void Restore(TimelineEntry entry, long order)
    {
        _entries.Add(entry.Sequence, entry);
        if (entry.Message.Id is { Length: > 0 } id)
        {
            _byId.Add(id, entry);
        }

        entry.PinOrder = order;
    }

    internal void Remove(TimelineEntry entry)
    {
        if (entry.PinOrder == 0)
        {
            return;
        }

        _entries.Remove(entry.Sequence);
        if (entry.Message.Id is { Length: > 0 } id)
        {
            _byId.Remove(id);
        }

        entry.PinOrder = 0;
    }

    internal IEnumerable<TimelineEntry> Merge(IEnumerable<TimelineEntry> rows)
    {
        IList<TimelineEntry> pins = _entries.Values;
        int index = 0;
        foreach (TimelineEntry row in rows)
        {
            while (index < pins.Count && pins[index].Sequence <= row.Sequence)
            {
                yield return pins[index++];
            }

            if (row.PinOrder == 0)
            {
                yield return row;
            }
        }
        while (index < pins.Count)
        {
            yield return pins[index++];
        }
    }
}
