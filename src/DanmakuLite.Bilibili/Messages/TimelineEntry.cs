namespace DanmakuLite.Bilibili.Messages;

/// <summary>消息在单个房间内的记录，已读状态由各标签和面板共享。</summary>
/// <param name="Sequence">本房间内按到达顺序分配的序号。</param>
/// <param name="Message">原始消息。</param>
public sealed record TimelineEntry(long Sequence, LiveMessage Message)
{
    /// <summary>是否为普通、特殊或大航海进场。</summary>
    public bool IsEntrance =>
        Message.Event is LiveEventKind.Enter or LiveEventKind.EntryEffect or LiveEventKind.GuardEntry;
    /// <summary>是否已由用户或界面标记为已读。</summary>
    public bool IsMarkedRead { get; internal set; }
    /// <summary>是否已因撤回、配对或订正失效。</summary>
    public bool IsInvalidated { get; internal set; }
    /// <summary>置顶的先后顺序，零表示未置顶。</summary>
    public long PinOrder { get; internal set; }
    // 暂停的列表可能持有已离开回看窗口的记录。只保留归属标记，不反向引用整个房间。
    internal object? TimelineKey { get; init; }
    internal bool WasRetained { get; set; }
    internal bool RetainIfRenewed { get; set; }

    // with 副本是独立快照，不继承操作原时间线的权限。
    private TimelineEntry(TimelineEntry original)
    {
        Sequence = original.Sequence;
        Message = original.Message;
        IsMarkedRead = original.IsMarkedRead;
        IsInvalidated = original.IsInvalidated;
        PinOrder = original.PinOrder;
    }

    // 已读和置顶状态变化不影响记录的身份或哈希值。
    /// <inheritdoc/>
    public bool Equals(TimelineEntry? other) =>
        other != null && Sequence == other.Sequence && Message == other.Message;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Sequence, Message);
}
