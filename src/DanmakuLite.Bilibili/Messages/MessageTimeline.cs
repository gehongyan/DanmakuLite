namespace DanmakuLite.Bilibili.Messages;

/// <summary>Single-room replay window, shared by the socket and the UI refresh timer.</summary>
public sealed class MessageTimeline
{
    public const int PinLimit = 50;
    private readonly Lock _gate = new();
    private readonly object _timelineKey = new();
    private readonly LinkedList<TimelineEntry> _rows = [];
    private readonly RetainedMessages _retained = new();
    // 按时间线序号存放，便于和回看记录线性合并。展示顺序另用 PinOrder。
    private readonly SortedList<long, TimelineEntry> _pins = [];
    private readonly Dictionary<string, TimelineEntry> _pinnedIds = new(StringComparer.Ordinal);
    private long _pinOrder;
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    // 购买项可能比编号更早离开回看窗口。弱引用只用于让暂停中的旧行失效。
    private readonly Dictionary<string, (WeakReference<TimelineEntry> Entry, bool Read)> _purchases = new(StringComparer.Ordinal);
    private readonly HashSet<string> _recalled = new(StringComparer.Ordinal);
    private readonly Queue<string> _recentRecalls = new();
    private readonly Queue<string> _recent = new();
    private readonly string?[] _guardIcons = new string?[4];
    private readonly Dictionary<LiveEventKind, string> _statistics = [];
    private IReadOnlyList<RankEntry> _ranking = [];
    private readonly EntranceTracker _entrances;
    private HashSet<LiveEventKind>? _visible;
    private long _statisticsRevision;
    private bool? _live;
    private readonly int _capacity;
    private long _sequence;
    private long _revision;
    private long _nonEntranceRevision;

    public MessageTimeline(int capacity = 500, TimeProvider? timeProvider = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _capacity = capacity;
        _entrances = new EntranceTracker(timeProvider ?? TimeProvider.System);
    }

    public long Revision => Interlocked.Read(ref _revision);
    public long NonEntranceRevision => Interlocked.Read(ref _nonEntranceRevision);
    public long StatisticsRevision => Interlocked.Read(ref _statisticsRevision);

    private void Changed(bool nonEntrance = true)
    {
        if (nonEntrance) Interlocked.Increment(ref _nonEntranceRevision);
        Interlocked.Increment(ref _revision);
    }

    public LiveMessage? RecentEntrance(TimeSpan lifetime, LiveEventKind? kind = null)
    {
        lock (_gate) return _entrances.Recent(lifetime, kind);
    }

    public LiveMessage? RecentEntrance(TimeSpan lifetime, bool enter, bool effect, bool guard)
    {
        lock (_gate) return _entrances.Recent(lifetime, enter, effect, guard);
    }

    public void SetVisibleEvents(IEnumerable<LiveEventKind> events, bool captainOnly = false)
    {
        lock (_gate)
        {
            _visible = events.ToHashSet();
            _entrances.SetVisibleEvents(_visible, captainOnly);
            Changed();
            Interlocked.Increment(ref _statisticsRevision);
        }
    }

    private bool IsVisible(LiveMessage message) =>
        _visible == null || message.Category is not { } kind ||
        _visible.Contains(kind) && (kind != LiveEventKind.GuardEntry || _entrances.IncludesGuard(message));

    public void SetRetainedEvents(IEnumerable<LiveEventKind> events)
    {
        lock (_gate)
            if (_retained.Configure(events, _rows)) Changed();
    }

    public bool SetPinned(TimelineEntry entry, bool pinned)
    {
        lock (_gate)
        {
            if (entry == null || entry.IsInvalidated || !ReferenceEquals(entry.TimelineKey, _timelineKey))
                return false;
            var id = entry.Message.Id;
            if (id != null && _recalled.Contains(id)) return false;
            if ((entry.PinOrder > 0) == pinned) return true;
            if (pinned)
            {
                if (_pins.Count >= PinLimit) return false;
                // 暂停阅读时仍可置顶已离开回看窗口的行，但不能覆盖重发或订正后的同编号记录。
                if (!string.IsNullOrEmpty(id) && (_pinnedIds.ContainsKey(id)
                    || _retained.Find(id) is { } saved && !ReferenceEquals(saved, entry)
                    || _rows.Any(row => row.Message.Id == id && !ReferenceEquals(row, entry)))) return false;
                Pin(entry, ++_pinOrder);
            }
            else Unpin(entry);
            Changed();
            return true;
        }
    }

    private void Pin(TimelineEntry entry, long order)
    {
        _pins.Add(entry.Sequence, entry);
        if (entry.Message.Id is { Length: > 0 } id) _pinnedIds.Add(id, entry);
        entry.PinOrder = order;
    }

    private void Unpin(TimelineEntry entry)
    {
        if (entry.PinOrder == 0) return;
        _pins.Remove(entry.Sequence);
        if (entry.Message.Id is { Length: > 0 } id) _pinnedIds.Remove(id);
        entry.PinOrder = 0;
    }

    private void Invalidate(TimelineEntry entry)
    {
        entry.IsInvalidated = true;
        _retained.Remove(entry);
        Unpin(entry);
    }

    public void SetRead(TimelineEntry entry, bool read)
    {
        lock (_gate)
            if (SetReadCore(entry, read)) Changed();
    }

    public void MarkRead(IEnumerable<TimelineEntry> entries)
    {
        lock (_gate)
        {
            bool changed = false;
            foreach (var entry in entries) changed |= SetReadCore(entry, true);
            if (changed) Changed();
        }
    }

    private bool SetReadCore(TimelineEntry entry, bool read)
    {
        if (entry.IsInvalidated || !ReferenceEquals(entry.TimelineKey, _timelineKey) || entry.IsMarkedRead == read)
            return false;
        var id = entry.Message.Id;
        if (!read && id != null && _recalled.Contains(id)) return false;
        entry.IsMarkedRead = read;
        if (entry.Message.Event == LiveEventKind.Guard && id != null && _purchases.TryGetValue(id, out var order)
            && order.Entry.TryGetTarget(out var original) && ReferenceEquals(original, entry))
            _purchases[id] = (order.Entry, read);
        if (!entry.WasRetained) return true;
        if (!read) _retained.Add(entry);
        else if (_retained.Remove(entry) && !string.IsNullOrEmpty(id)) Remember(id);
        return true;
    }

    public static bool IsStatistic(LiveEventKind kind) => kind is LiveEventKind.Online or LiveEventKind.Watched
        or LiveEventKind.LikeCount or LiveEventKind.HighEnergy or LiveEventKind.Rank
        or LiveEventKind.Followers or LiveEventKind.FanClub;

    public LiveEventKind[] MissingStatistics()
    {
        lock (_gate)
            return _visible?.Where(kind => IsStatistic(kind) && !_statistics.ContainsKey(kind)).ToArray() ?? [];
    }

    public void SeedStatistics(IReadOnlyDictionary<LiveEventKind, string> values)
    {
        lock (_gate)
        {
            if (_visible == null) return;
            bool changed = false;
            // 请求期间可能收到了实时推送，或用户关闭了对应的统计项。
            foreach (var (kind, value) in values)
                if (IsStatistic(kind) && _visible.Contains(kind) && !string.IsNullOrWhiteSpace(value))
                    changed |= _statistics.TryAdd(kind, value);
            if (changed) Interlocked.Increment(ref _statisticsRevision);
        }
    }

    public Dictionary<LiveEventKind, string> ReadStatistics()
    {
        lock (_gate)
            return _statistics.Where(kv => _visible?.Contains(kv.Key) != false).ToDictionary();
    }

    public IReadOnlyList<RankEntry> ReadRanking()
    {
        lock (_gate) return _visible?.Contains(LiveEventKind.Rank) == false ? [] : _ranking;
    }

    public HashSet<string> ReadRecalledIds()
    {
        lock (_gate) return new(_recalled, StringComparer.Ordinal);
    }

    public void ClearStatistics()
    {
        lock (_gate)
        {
            _entrances.Clear();
            if (_statistics.Count == 0) return;
            _statistics.Clear();
            _ranking = [];
            Interlocked.Increment(ref _statisticsRevision);
        }
    }

    private void AcceptStatistic(LiveMessage message)
    {
        if (message.Event is not { } stat) return;
        bool changed = _statistics.GetValueOrDefault(stat) != message.Text;
        if (stat == LiveEventKind.Rank)
        {
            // 榜首不变时，其他名次仍可能变化。以只读快照交给界面，避免持锁绘制。
            var ranking = message.Ranking?.Take(RankEntry.MaxRank) ?? [];
            if (!_ranking.SequenceEqual(ranking))
            {
                _ranking = [.. ranking];
                changed = true;
            }
        }
        if (!changed) return;
        _statistics[stat] = message.Text;
        if (_visible?.Contains(stat) != false) Interlocked.Increment(ref _statisticsRevision);
    }

    public void Accept(LiveMessage message)
    {
        if (message.Event == LiveEventKind.RoomChange) return;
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
                AcceptStatistic(message);
                return;
            }
            if (message.Kind == MessageKind.SuperChatDelete)
            {
                if (_visible?.Contains(LiveEventKind.SuperChatRecall) != true || message.Id is not { Length: > 0 } target)
                    return;
                // SC 撤回是独立的通知，原留言仍可阅读、置顶和标记已读。
                var original = (_pinnedIds.GetValueOrDefault(target) ?? _retained.Find(target) ??
                    _rows.FirstOrDefault(row => row.Message.Id == target))?.Message;
                if (original != null && original.Kind != MessageKind.SuperChat) return;
                var number = target.StartsWith("sc-", StringComparison.Ordinal) ? target[3..] : target;
                var name = original?.IsAnonymous == true ? "匿名用户" : original?.Nickname ?? "";
                var text = original == null ? $"醒目留言已撤回（编号 {number}）" : $"醒目留言已撤回「{original.Text}」";
                message = new LiveMessage(MessageKind.Interaction, name, text, message.SentAt, $"recall-{target}",
                    UserId: original is { IsAnonymous: false } ? original.UserId : 0)
                {
                    Event = LiveEventKind.SuperChatRecall,
                    IsAnonymous = original?.IsAnonymous == true,
                    TextWithoutNames = original?.TextWithoutNames is { } safe ? $"醒目留言已撤回「{safe}」" : null
                };
            }
            else if (message.Kind == MessageKind.ChatRecall)
            {
                if (message.Id is { Length: > 0 } removed)
                {
                    var node = _rows.First;
                    while (node != null && node.Value.Message.Id != removed) node = node.Next;
                    var original = node?.Value ?? _retained.Find(removed) ?? _pinnedIds.GetValueOrDefault(removed);
                    if (original != null && original.Message.Kind != MessageKind.Chat) return;
                    // 暂停阅读的窗口可能仍在展示已经超出回看容量的消息。
                    if (!_recalled.Add(removed)) return;
                    // 撤回按通知到达顺序单独保留，避免普通弹幕淘汰原消息编号时一并忘掉刚到的撤回。
                    _recentRecalls.Enqueue(removed);
                    if (_recentRecalls.Count > _capacity * 4) _recalled.Remove(_recentRecalls.Dequeue());
                    if (node != null) _rows.Remove(node);
                    if (original != null) Invalidate(original);
                    Changed();
                    if (original == null) return;
                }
                if (_visible?.Contains(LiveEventKind.Recall) != true) return;
                message = new LiveMessage(MessageKind.Interaction, "", "收到弹幕撤回通知", message.SentAt)
                    { Event = LiveEventKind.Recall };
            }

            // 新旧大航海通知可能先后到达。购买通知不一定能区分续费，以明确的续费通知为准。
            var id = message.Id;
            if (_recalled.Count != 0 && id != null && _recalled.Contains(id)) return;
            bool retain = _retained.Enabled(message);
            bool upgraded = false;
            bool markedRead = false;
            long pinOrder = 0;
            if (message.Event == LiveEventKind.GuardRenew && !string.IsNullOrEmpty(id))
            {
                upgraded = _purchases.Remove(id, out var purchase);
                var previous = _retained.Find(id) ?? _pinnedIds.GetValueOrDefault(id);
                if (upgraded)
                {
                    markedRead = purchase.Read;
                    if (previous == null) purchase.Entry.TryGetTarget(out previous);
                }
                if (previous != null)
                {
                    if (previous.Message.Event != LiveEventKind.Guard) return;
                    upgraded = true;
                    markedRead = previous.IsMarkedRead;
                    pinOrder = previous.PinOrder;
                    _rows.Remove(previous);
                    Invalidate(previous);
                    retain |= previous.RetainIfRenewed;
                    Changed();
                }
            }
            // 关闭的普通互动不挤占弹幕历史。受保护的大航海记录在重新开启显示后仍可回看。
            bool hidden = !retain && (message.Kind == MessageKind.Interaction || message.Event == LiveEventKind.Mirror)
                && !IsVisible(message);
            if (hidden && pinOrder == 0)
            {
                if (message.Event == LiveEventKind.GuardRenew && id != null) Remember(id);
                return;
            }
            if (!string.IsNullOrEmpty(id))
            {
                if (_retained.Find(id) != null || _pinnedIds.ContainsKey(id)) return;
                if (!Remember(id) && !upgraded) return;
            }
            if (message.Medal is { GuardLevel: >= 1 and <= 3 } medal)
            {
                if (medal.GuardIcon is { Length: > 0 } icon)
                    _guardIcons[medal.GuardLevel] = icon;
                else if (_guardIcons[medal.GuardLevel] is { } remembered)
                    message = message with { Medal = medal with { GuardIcon = remembered } };
            }
            var entry = new TimelineEntry(_sequence + 1, message)
            {
                TimelineKey = _timelineKey,
                IsMarkedRead = markedRead
            };
            if (entry.IsEntrance)
            {
                if (!_entrances.Accept(entry, out var replaced)) return;
                if (replaced != 0)
                {
                    var node = _rows.Last;
                    while (node != null && node.Value.Sequence > replaced) node = node.Previous;
                    TimelineEntry? prior;
                    if (node != null && node.Value.Sequence == replaced)
                    {
                        prior = node.Value;
                        _rows.Remove(node);
                    }
                    else prior = _pins.GetValueOrDefault(replaced);
                    if (prior != null)
                    {
                        entry.IsMarkedRead = prior.IsMarkedRead;
                        pinOrder = prior.PinOrder;
                        Invalidate(prior);
                    }
                }
            }
            _sequence = entry.Sequence;
            if (!hidden) _rows.AddLast(entry);
            if (pinOrder != 0) Pin(entry, pinOrder);
            if (message.Event == LiveEventKind.Guard && !string.IsNullOrEmpty(id))
                _purchases.Add(id, (new WeakReference<TimelineEntry>(entry), false));
            if (retain) _retained.Add(entry);
            bool changedOthers = !entry.IsEntrance || pinOrder != 0;
            if (_rows.Count > _capacity)
            {
                changedOthers |= !_rows.First!.Value.IsEntrance;
                _rows.RemoveFirst();
            }
            Changed(changedOthers);
        }
    }

    public TimelineEntry[] Read(MessageKind? kind = null, bool includeEntrances = true)
    {
        lock (_gate)
            return _retained.WithRecent(_rows).Where(e => (includeEntrances || !e.IsEntrance)
                && (kind == null || e.Message.Kind == kind) && IsVisible(e.Message)).ToArray();
    }

    public TimelineEntry[] ReadPinned()
    {
        lock (_gate)
            return _pins.Values.Where(entry => IsVisible(entry.Message)).OrderByDescending(entry => entry.PinOrder).ToArray();
    }

    public TimelineEntry[] ReadWithPins()
    {
        lock (_gate)
            return Entries(true).Where(entry => IsVisible(entry.Message)).ToArray();
    }

    // 列表刷新时复用接收缓冲区。只在锁内复制引用，后续显示、筛选和计数不会阻塞收包。
    public void CopyVisibleTo(List<TimelineEntry> destination, bool includePins)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Clear();
        lock (_gate)
        {
            destination.EnsureCapacity(_rows.Count);
            foreach (var entry in Entries(includePins))
                if (IsVisible(entry.Message)) destination.Add(entry);
        }
    }

    private IEnumerable<TimelineEntry> Entries(bool includePins)
    {
        var rows = _retained.WithRecent(_rows);
        return includePins && _pins.Count != 0 ? WithPins(rows) : rows;
    }

    private IEnumerable<TimelineEntry> WithPins(IEnumerable<TimelineEntry> rows)
    {
        var pins = _pins.Values;
        int index = 0;
        foreach (var row in rows)
        {
            while (index < pins.Count && pins[index].Sequence <= row.Sequence) yield return pins[index++];
            if (row.PinOrder == 0) yield return row;
        }
        while (index < pins.Count) yield return pins[index++];
    }

    private bool Remember(string id)
    {
        if (!_ids.Add(id)) return false;
        _recent.Enqueue(id);
        if (_recent.Count > _capacity * 4)
        {
            var expired = _recent.Dequeue();
            _ids.Remove(expired);
            if (_purchases.Count > 0) _purchases.Remove(expired);
        }
        return true;
    }
}
