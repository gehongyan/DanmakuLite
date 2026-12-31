namespace DanmakuLite.Bilibili.Messages;

/// <summary>回看保底分类的固定映射。界面拆分、合并和自定义视图不会增加分类数。</summary>
public sealed class HistoryCategories
{
    private readonly Dictionary<LiveEventKind, int> _groups = [];
    private readonly int _fallback;

    /// <summary>按事件集合创建互斥分类。没有细分事件的消息归入指定的默认类别。</summary>
    public HistoryCategories(IEnumerable<IEnumerable<LiveEventKind>> groups, LiveEventKind fallback)
    {
        ArgumentNullException.ThrowIfNull(groups);
        foreach (IEnumerable<LiveEventKind> group in groups)
        {
            int before = _groups.Count;
            foreach (LiveEventKind kind in group)
            {
                _groups.Add(kind, Count);
            }
            if (_groups.Count != before)
            {
                Count++;
            }
        }

        if (!_groups.TryGetValue(fallback, out _fallback))
        {
            throw new ArgumentException("默认事件必须属于一个回看分类。", nameof(fallback));
        }
    }

    /// <summary>参与保底的类别数。</summary>
    public int Count { get; }

    internal int Index(LiveMessage message) =>
        message.Category is { } kind ? _groups.GetValueOrDefault(kind, _fallback) : _fallback;
}
