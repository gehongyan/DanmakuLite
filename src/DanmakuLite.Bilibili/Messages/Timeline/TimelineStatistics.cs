using System.Collections.ObjectModel;

namespace DanmakuLite.Bilibili.Messages.Timeline;

// 由 MessageTimeline 在同一把锁下更新。只有统计发生变化时才让界面重画统计栏。
internal sealed class TimelineStatistics
{
    private readonly Dictionary<LiveEventKind, string> _values = [];
    private ReadOnlyCollection<RankEntry> _ranking = ReadOnlyCollection<RankEntry>.Empty;
    private HashSet<LiveEventKind>? _visible;
    private long _revision;

    internal long Revision => Interlocked.Read(ref _revision);

    internal void SetVisible(HashSet<LiveEventKind> visible)
    {
        _visible = visible;
        Interlocked.Increment(ref _revision);
    }

    internal LiveEventKind[] Missing() =>
        _visible?.Where(kind => MessageTimeline.IsStatistic(kind) && !_values.ContainsKey(kind)).ToArray() ?? [];

    internal void Seed(IReadOnlyDictionary<LiveEventKind, string> values)
    {
        if (_visible == null)
        {
            return;
        }

        // 请求期间可能收到了实时推送，或用户关闭了对应的统计项。
        bool changed = false;
        foreach ((LiveEventKind kind, string value) in values)
        {
            if (_visible.Contains(kind) && MessageTimeline.IsStatistic(kind) && !string.IsNullOrWhiteSpace(value))
            {
                changed |= _values.TryAdd(kind, value);
            }
        }

        if (changed)
        {
            Interlocked.Increment(ref _revision);
        }
    }

    internal Dictionary<LiveEventKind, string> Read() =>
        _values.Where(pair => _visible?.Contains(pair.Key) != false).ToDictionary();

    internal IReadOnlyList<RankEntry> ReadRanking() =>
        _visible?.Contains(LiveEventKind.Rank) == false ? [] : _ranking;

    internal void Clear()
    {
        if (_values.Count == 0)
        {
            return;
        }

        _values.Clear();
        _ranking = ReadOnlyCollection<RankEntry>.Empty;
        Interlocked.Increment(ref _revision);
    }

    internal void Accept(LiveMessage message)
    {
        if (message.Event is not { } stat)
        {
            return;
        }

        bool changed = _values.GetValueOrDefault(stat) != message.Text;
        if (stat == LiveEventKind.Rank)
        {
            // 榜首不变时，其他名次仍可能变化。以只读快照交给界面，避免持锁绘制。
            if (UpdateRanking(message.Ranking))
            {
                changed = true;
            }
        }
        if (!changed)
        {
            return;
        }

        _values[stat] = message.Text;
        if (_visible?.Contains(stat) != false)
        {
            Interlocked.Increment(ref _revision);
        }
    }

    private bool UpdateRanking(IReadOnlyList<RankEntry>? current)
    {
        current ??= [];
        int count = Math.Min(current.Count, RankEntry.MaxRank);
        int index = 0;
        if (_ranking.Count == count)
        {
            while (index < count && _ranking[index] == current[index])
            {
                index++;
            }

            if (index == count)
            {
                return false;
            }
        }

        RankEntry[] snapshot = new RankEntry[count];
        for (int position = 0; position < count; position++)
        {
            snapshot[position] = current[position];
        }

        _ranking = Array.AsReadOnly(snapshot);
        return true;
    }
}
