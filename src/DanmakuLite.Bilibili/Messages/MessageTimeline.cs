namespace DanmakuLite.Bilibili.Messages;

/// <summary>Single-room replay window, shared by the socket and the UI refresh timer.</summary>
public sealed class MessageTimeline
{
    private readonly Lock _gate = new();
    private readonly LinkedList<TimelineEntry> _rows = [];
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private readonly HashSet<string> _recalled = new(StringComparer.Ordinal);
    private readonly Queue<string> _recent = new();
    private readonly string?[] _guardIcons = new string?[4];
    private readonly Dictionary<LiveEventKind, string> _statistics = [];
    private readonly Dictionary<LiveEventKind, LinkedListNode<TimelineEntry>> _batches = [];
    private HashSet<LiveEventKind>? _visible;
    private long _statisticsRevision;
    private bool? _live;
    private readonly int _capacity;
    private long _sequence;
    private long _revision;

    public MessageTimeline(int capacity = 500)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _capacity = capacity;
    }

    public long Revision => Interlocked.Read(ref _revision);
    public long StatisticsRevision => Interlocked.Read(ref _statisticsRevision);

    public void SetVisibleEvents(IEnumerable<LiveEventKind> events)
    {
        lock (_gate)
        {
            _visible = events.ToHashSet();
            foreach (var kind in _batches.Keys)
                if (!_visible.Contains(kind)) _batches.Remove(kind);
            Interlocked.Increment(ref _revision);
            Interlocked.Increment(ref _statisticsRevision);
        }
    }

    private bool IsVisible(LiveMessage message) =>
        _visible == null || message.Category is not { } kind || _visible.Contains(kind);

    public Dictionary<LiveEventKind, string> ReadStatistics()
    {
        lock (_gate)
            return _statistics.Where(kv => _visible?.Contains(kv.Key) != false).ToDictionary();
    }

    public HashSet<string> ReadRecalledIds()
    {
        lock (_gate) return new(_recalled, StringComparer.Ordinal);
    }

    public void ClearStatistics()
    {
        lock (_gate)
        {
            if (_statistics.Count == 0) return;
            _statistics.Clear();
            Interlocked.Increment(ref _statisticsRevision);
        }
    }

    public void Accept(LiveMessage message)
    {
        lock (_gate)
        {
            if (message.Event is LiveEventKind.LiveStart or LiveEventKind.LiveEnd or LiveEventKind.CutOff)
            {
                bool live = message.Event == LiveEventKind.LiveStart;
                if (_live == live && message.Event != LiveEventKind.CutOff) return;
                _live = live;
            }
            if (message.Kind == MessageKind.Statistic)
            {
                if (message.Event is { } stat && _statistics.GetValueOrDefault(stat) != message.Text)
                {
                    _statistics[stat] = message.Text;
                    if (_visible?.Contains(stat) != false) Interlocked.Increment(ref _statisticsRevision);
                }
                return;
            }
            if (message.Kind is MessageKind.SuperChatDelete or MessageKind.ChatRecall)
            {
                bool sc = message.Kind == MessageKind.SuperChatDelete;
                if (message.Id is { Length: > 0 } removed)
                {
                    Remember(removed);
                    var node = _rows.First;
                    while (node != null && node.Value.Message.Id != removed) node = node.Next;
                    if (node != null && node.Value.Message.Kind != (sc ? MessageKind.SuperChat : MessageKind.Chat)) return;
                    // 暂停阅读的窗口可能仍在展示已经超出回看容量的消息。
                    if (!_recalled.Add(removed)) return;
                    if (node != null) _rows.Remove(node);
                    Interlocked.Increment(ref _revision);
                    if (node == null) return;
                }
                else if (sc) return;
                var notice = sc ? LiveEventKind.SuperChatRecall : LiveEventKind.Recall;
                if (_visible?.Contains(notice) != true) return;
                message = new LiveMessage(MessageKind.Interaction, "", sc ? "一条醒目留言已撤回" : "收到弹幕撤回通知",
                    message.SentAt) { Event = notice };
            }

            // 新旧大航海通知可能先后到达。购买通知不一定能区分续费，以明确的续费通知为准。
            var id = message.Id;
            bool upgraded = false;
            if (message.Event == LiveEventKind.GuardRenew && id != null && _ids.Contains(id))
            {
                var guard = _rows.FirstOrDefault(e => e.Message.Id == id && e.Message.Event == LiveEventKind.Guard);
                if (guard == null) return;
                _rows.Remove(guard);
                Interlocked.Increment(ref _revision);
                upgraded = true;
            }
            // 关闭的互动不挤占弹幕历史。原有弹幕、礼物和 SC 可切换显示后回看。
            if ((message.Kind == MessageKind.Interaction || message.Event == LiveEventKind.Mirror) && !IsVisible(message))
            {
                if (message.Event == LiveEventKind.GuardRenew && id != null) Remember(id);
                return;
            }
            if (!upgraded && !string.IsNullOrEmpty(id) && !Remember(id)) return;
            if (message.Medal is { GuardLevel: >= 1 and <= 3 } medal)
            {
                if (medal.GuardIcon is { Length: > 0 } icon)
                    _guardIcons[medal.GuardLevel] = icon;
                else if (_guardIcons[medal.GuardLevel] is { } remembered)
                    message = message with { Medal = medal with { GuardIcon = remembered } };
            }
            if (message.Event is LiveEventKind.Enter or LiveEventKind.Like)
                message = MergeActivity(message);
            var added = _rows.AddLast(new TimelineEntry(++_sequence, message));
            if (message.Event is LiveEventKind.Enter or LiveEventKind.Like) _batches[message.Event.Value] = added;
            if (_rows.Count > _capacity) _rows.RemoveFirst();
            Interlocked.Increment(ref _revision);
        }
    }

    public TimelineEntry[] Read(MessageKind? kind = null)
    {
        lock (_gate)
            return _rows.Where(e => (kind == null || e.Message.Kind == kind) && IsVisible(e.Message)).ToArray();
    }

    private LiveMessage MergeActivity(LiveMessage message)
    {
        // 窗口从第一条的时间起算。合并时也保留这个起点，持续点赞不会无限延长同一个窗口。
        if (!_batches.TryGetValue(message.Event!.Value, out var node) || node.List == null) return message;
        var previous = node.Value.Message;
        if ((message.SentAt - previous.SentAt).TotalSeconds is < 0 or >= 10) return message;
        _rows.Remove(node);
        int count = (int)Math.Min(int.MaxValue, (long)previous.Count + message.Count);
        return previous with
        {
            Nickname = "", UserId = 0, Medal = null, Count = count,
            Text = message.Event == LiveEventKind.Like ? $"收到 {count} 个赞" : $"{count} 次进场"
        };
    }

    private bool Remember(string id)
    {
        if (!_ids.Add(id)) return false;
        _recent.Enqueue(id);
        if (_recent.Count > _capacity * 4)
        {
            var expired = _recent.Dequeue();
            _ids.Remove(expired);
            _recalled.Remove(expired);
        }
        return true;
    }
}
