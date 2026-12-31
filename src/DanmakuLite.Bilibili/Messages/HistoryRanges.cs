namespace DanmakuLite.Bilibili.Messages;

/// <summary>与界面快照一起取得的各列表起点。判断范围前须先按该列表的事件类型筛选。</summary>
public sealed class HistoryRanges
{
    private readonly Dictionary<uint, long> _starts = [];
    private readonly HashSet<long> _protected = [];
    private long _recent;

    internal void Reset(long recent)
    {
        _recent = recent;
        _starts.Clear();
        _protected.Clear();
    }

    internal void Set(uint key, long sequence) => _starts[key] = sequence;

    internal void Protect(long sequence) => _protected.Add(sequence);

    /// <summary>指定列表是否仍保留该行。零代表全房间时间线，置顶与重要未读另行保护。</summary>
    public bool Includes(long sequence, uint group = 0) =>
        sequence >= _recent || _starts.TryGetValue(group, out long first) && sequence >= first
        || _protected.Contains(sequence);
}
