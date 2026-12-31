namespace DanmakuLite.Bilibili.Messages;

/// <summary>时间线的累计事件、最近记录与容量。只含数值，不复制消息。</summary>
/// <param name="Received">送达时间线的事件数，含统计、去重和筛选前的事件。</param>
/// <param name="Appended">分配过序号的记录数。</param>
/// <param name="Evicted">因达到或调低容量而移出最近记录的条数。</param>
/// <param name="Count">最近记录的条数。</param>
/// <param name="Capacity">最近记录的上限。</param>
public readonly record struct TimelineActivity(long Received, long Appended, long Evicted, int Count, int Capacity)
{
    /// <summary>仅因分类或组合回看而保留、已离开全房间时间线的去重行数。</summary>
    public int ExtraHistory { get; init; }
}
