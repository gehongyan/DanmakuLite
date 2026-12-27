namespace DanmakuLite.Bilibili.Messages;

public sealed record TimelineEntry(long Sequence, LiveMessage Message)
{
    public bool IsEntrance => Message.Event is LiveEventKind.Enter or LiveEventKind.EntryEffect or LiveEventKind.GuardEntry;
    public bool IsMarkedRead { get; internal set; }
    public bool IsInvalidated { get; internal set; }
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
    public bool Equals(TimelineEntry? other) =>
        other != null && Sequence == other.Sequence && Message == other.Message;

    public override int GetHashCode() => HashCode.Combine(Sequence, Message);
}
