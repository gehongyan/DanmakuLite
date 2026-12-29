namespace DanmakuLite.Bilibili.Messages.Timeline;

// 只记录进场配对所需的信息，不额外保留已离开回看窗口的消息及其用户资料。
internal readonly record struct PendingEntrance(
    LiveEventKind Kind,
    DateTimeOffset Sent,
    long Received,
    long Sequence,
    bool Abbreviated);
