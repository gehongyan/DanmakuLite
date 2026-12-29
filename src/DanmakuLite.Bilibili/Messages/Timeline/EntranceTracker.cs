using DanmakuLite.Bilibili.Messages.Senders;

namespace DanmakuLite.Bilibili.Messages.Timeline;

internal sealed class EntranceTracker(TimeProvider clock)
{
    private const int UserLimit = 2_000;
    private static readonly TimeSpan PairWindow = TimeSpan.FromSeconds(2);
    private readonly Dictionary<long, PendingEntrance?> _users = [];
    private readonly Queue<long> _order = new();
    private readonly Dictionary<LiveEventKind, (LiveMessage Message, long Received, long Sequence)> _recent = [];
    private (bool Enter, bool Effect, bool Guard, bool CaptainOnly) _enabled = (true, true, true, false);
    private bool _pair = true;
    private LiveEventKind? _latest;

    public LiveMessage? Recent(TimeSpan lifetime, LiveEventKind? kind)
    {
        return (kind ?? _latest) is { } selected
            && _recent.TryGetValue(selected, out (LiveMessage Message, long Received, long Sequence) recent)
            && clock.GetElapsedTime(recent.Received) < lifetime ? recent.Message : null;
    }

    public LiveMessage? Recent(TimeSpan lifetime, bool enter, bool effect, bool guard)
    {
        long newest = 0;
        LiveEventKind? selected = null;
        foreach ((LiveEventKind kind, (LiveMessage Message, long Received, long Sequence) item) in _recent)
        {
            if (item.Sequence <= newest || kind == LiveEventKind.Enter && !enter
                || kind == LiveEventKind.EntryEffect && !effect || kind == LiveEventKind.GuardEntry && !guard)
            {
                continue;
            }

            newest = item.Sequence;
            selected = kind;
        }
        return selected == null ? null : Recent(lifetime, selected);
    }

    public bool IncludesGuard(LiveMessage message) => !_enabled.CaptainOnly || message.GuardLevel == 3;

    public void SetVisibleEvents(HashSet<LiveEventKind> visible, bool captainOnly)
    {
        bool guard = visible.Contains(LiveEventKind.GuardEntry);
        (bool, bool, bool guard, bool) current =
            (visible.Contains(LiveEventKind.Enter), visible.Contains(LiveEventKind.EntryEffect),
            guard, guard && captainOnly);
        if (current == _enabled)
        {
            return;
        }

        _enabled = current;
        if (!_enabled.Enter)
        {
            _recent.Remove(LiveEventKind.Enter);
        }

        if (!_enabled.Effect)
        {
            _recent.Remove(LiveEventKind.EntryEffect);
        }

        if (!_enabled.Guard
            || _recent.TryGetValue(
                LiveEventKind.GuardEntry,
                out (LiveMessage Message, long Received, long Sequence) tip) && !IncludesGuard(tip.Message))
        {
            _recent.Remove(LiveEventKind.GuardEntry);
        }

        if (_latest is { } kind && !_recent.ContainsKey(kind))
        {
            _latest = null;
        }

        _pair = _enabled.Enter && (_enabled.Effect || _enabled.Guard) || _enabled.Effect && _enabled.Guard;
        _users.Clear();
        _order.Clear();
    }

    public void Clear()
    {
        _latest = null;
        _recent.Clear();
        _users.Clear();
        _order.Clear();
    }

    internal void CorrectRecentName(TimelineEntry entry)
    {
        if (entry.Message.Event is { } kind && _recent.TryGetValue(kind, out var tip)
            && tip.Sequence == entry.Sequence)
        {
            _recent[kind] = (entry.Message, tip.Received, tip.Sequence);
        }
    }

    public bool Accept(TimelineEntry entry, out long paired)
    {
        paired = 0;
        LiveMessage message = entry.Message;
        if (message.Event is not { } kind)
        {
            return false;
        }

        long received = clock.GetTimestamp();
        long uid = message.UserId;
        if (_pair && uid > 0 && !message.IsAnonymous)
        {
            // 同次进场优先保留大航海通知，其余组合保留先到的一条。
            if (_users.TryGetValue(uid, out PendingEntrance? pending))
            {
                if (pending is { } prior && prior.Kind != kind
                    && (prior.Sent - message.SentAt).Duration() <= PairWindow
                    && clock.GetElapsedTime(prior.Received, received) <= PairWindow)
                {
                    // 一条进场只配对一次，避免吞掉随后同一用户的新进场。
                    _users[uid] = null;
                    if (kind != LiveEventKind.GuardEntry)
                    {
                        // 保留原行，仅在原昵称可能需要补全时回查时间线。
                        paired = prior.Abbreviated ? prior.Sequence : 0;
                        return false;
                    }

                    paired = prior.Sequence;
                    if (_recent.TryGetValue(prior.Kind, out (LiveMessage Message, long Received, long Sequence) tip)
                        && tip.Sequence == paired)
                    {
                        _recent.Remove(prior.Kind);
                    }
                }
            }
            else
            {
                if (_order.Count == UserLimit)
                {
                    _users.Remove(_order.Dequeue());
                }

                _order.Enqueue(uid);
            }
            if (paired == 0)
            {
                _users[uid] = new PendingEntrance(kind, message.SentAt, received, entry.Sequence,
                    SenderName.IsAbbreviated(message.Nickname));
            }
        }

        _latest = kind;
        _recent[kind] = (message, received, entry.Sequence);
        return true;
    }
}
