using System.Collections.Immutable;

namespace DanmakuLite.Bilibili.Messages;

public sealed record TimelineEntry(long Sequence, LiveMessage Message)
{
    private const int EntranceLimit = 100;
    private readonly ImmutableList<LiveMessage>? _entrances;

    public long EntranceGroupId { get; }
    public IReadOnlyList<LiveMessage>? Entrances => _entrances;

    internal TimelineEntry(long sequence, LiveMessage summary, LiveMessage entrance, TimelineEntry? previous)
        : this(sequence, summary)
    {
        // 合并时行序号会变化，展开状态跟随组首序号。与已发布的快照共享未改动的节点。
        EntranceGroupId = previous?.EntranceGroupId ?? sequence;
        var details = previous?._entrances ?? ImmutableList<LiveMessage>.Empty;
        if (details.Count >= EntranceLimit) details = details.RemoveAt(0);
        _entrances = details.Add(entrance);
    }
}
