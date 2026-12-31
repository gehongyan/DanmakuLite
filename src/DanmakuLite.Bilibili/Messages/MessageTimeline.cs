using DanmakuLite.Bilibili.Messages.Senders;
using DanmakuLite.Bilibili.Messages.Timeline;

namespace DanmakuLite.Bilibili.Messages;

/// <summary>单个直播间的消息回看、已读与统计状态，由收包线程和界面共享。</summary>
public sealed class MessageTimeline
{
    /// <summary>单个房间最多同时置顶的记录数。</summary>
    public const int PinLimit = 50;

    /// <summary>不指定容量时保留的最近消息条数。</summary>
    public const int DefaultCapacity = 500;

    private readonly Lock _gate = new();
    private readonly object _timelineKey = new();
    private readonly RecentHistory _history = new();
    private LinkedList<TimelineEntry> Rows => _history.Rows;
    private readonly RetainedMessages _retained = new();
    private readonly PinnedMessages _pins = new();
    private readonly TimelineStatistics _statistics = new();
    private readonly TimelineIdentifiers _identifiers;
    private readonly EntranceTracker _entrances;
    private readonly string?[] _guardIcons = new string?[4];
    private int _capacity;
    private HistoryCategories? _categories;
    private int _minimum;
    private uint[] _activePanels = [];
    private HashSet<LiveEventKind>? _visible;
    private bool? _live;
    private long _received;
    private long _sequence;
    private long _revision;
    private long _nonEntranceRevision;

    /// <summary>创建独立的房间时间线。</summary>
    /// <param name="capacity">最近记录的容量，不含额外保留的置顶和重要未读。</param>
    /// <param name="timeProvider">进场配对和短时提示使用的时钟，默认使用系统时钟。</param>
    /// <exception cref="ArgumentOutOfRangeException">容量必须为正数。</exception>
    public MessageTimeline(int capacity = DefaultCapacity, TimeProvider? timeProvider = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _capacity = capacity;
        _identifiers = new TimelineIdentifiers(capacity);
        _entrances = new EntranceTracker(timeProvider ?? TimeProvider.System);
    }

    /// <summary>调整最近消息的容量，保留已配置的分类规则。</summary>
    public void Resize(int capacity)
    {
        lock (_gate)
        {
            ApplyHistory(capacity, _categories, _minimum);
        }
    }

    /// <summary>调整全房间及组合列表的容量。单类可另外保留最近的若干条，所有列表共享原记录。</summary>
    public void ConfigureHistory(int capacity, HistoryCategories? categories, int minimum)
    {
        lock (_gate)
        {
            ApplyHistory(capacity, categories, minimum);
        }
    }

    private void ApplyHistory(int capacity, HistoryCategories? categories, int minimum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegative(minimum);
        bool sameGroups = categories?.Matches(_categories) ?? _categories == null;
        if (_capacity == capacity && sameGroups && _minimum == minimum)
        {
            return;
        }

        _capacity = capacity;
        _categories = categories;
        _minimum = minimum;
        _identifiers.Resize(capacity);
        _history.Configure(capacity, categories, minimum, _activePanels);
        Changed();
    }

    /// <summary>随窗口实际分栏补充分组。临时收为单栏不应丢失保存布局中的组合历史。</summary>
    public void SetActiveHistoryPanels(ReadOnlySpan<uint> panels)
    {
        lock (_gate)
        {
            if (_activePanels.AsSpan().SequenceEqual(panels))
            {
                return;
            }

            // 保存的分栏已被索引。仅改变面板的顺序、宽度或浮动状态时无需重扫历史。
            bool rebuild = _categories != null
                && (_categories.HasTemporaryPanels(_activePanels) || _categories.HasTemporaryPanels(panels));
            _activePanels = panels.ToArray();
            if (rebuild)
            {
                _history.Configure(_capacity, _categories, _minimum, _activePanels);
                Changed();
            }
        }
    }

    /// <summary>最近一次分配的记录序号，供界面标记同步进度。</summary>
    public long LastSequence => Volatile.Read(ref _sequence);

    /// <summary>读取同一时刻的历史和流量计数，不遍历或复制消息。</summary>
    public TimelineActivity ReadActivity()
    {
        lock (_gate)
        {
            return new TimelineActivity(_received, _sequence, _history.Evicted, _history.Count, _capacity)
            {
                ExtraHistory = Rows.Count - _history.Count
            };
        }
    }

    /// <summary>消息或可见性变化的版本号，供界面跳过无变化的刷新。</summary>
    public long Revision => Interlocked.Read(ref _revision);
    /// <summary>忽略仅涉及普通进场列表刷新的版本号。</summary>
    public long NonEntranceRevision => Interlocked.Read(ref _nonEntranceRevision);
    /// <summary>统计栏或榜单需要刷新的版本号。</summary>
    public long StatisticsRevision => _statistics.Revision;

    private void Changed(bool nonEntrance = true)
    {
        if (nonEntrance)
        {
            Interlocked.Increment(ref _nonEntranceRevision);
        }

        Interlocked.Increment(ref _revision);
    }

    /// <summary>获取最近一次进场。</summary>
    /// <param name="lifetime">从本机收到通知起计算的展示时长。</param>
    /// <param name="kind">限定的进场类型，留空时选用最近一次进场的类型。</param>
    /// <returns>尚在展示期内的进场消息，超时或缺失时返回空。</returns>
    public LiveMessage? RecentEntrance(TimeSpan lifetime, LiveEventKind? kind = null)
    {
        lock (_gate)
        {
            return _entrances.Recent(lifetime, kind);
        }
    }

    /// <summary>从指定的进场类型中选择最近一条提示。</summary>
    /// <param name="lifetime">从本机收到通知起计算的展示时长。</param>
    /// <param name="enter">包含普通进场。</param>
    /// <param name="effect">包含特殊进场。</param>
    /// <param name="guard">包含大航海进场。</param>
    /// <returns>符合条件且尚未过期的消息，找不到时返回空。</returns>
    public LiveMessage? RecentEntrance(TimeSpan lifetime, bool enter, bool effect, bool guard)
    {
        lock (_gate)
        {
            return _entrances.Recent(lifetime, enter, effect, guard);
        }
    }

    /// <summary>更新消息和统计可见范围，并同步进场配对规则。</summary>
    /// <param name="events">当前启用的事件。</param>
    public void SetVisibleEvents(IEnumerable<LiveEventKind> events)
    {
        lock (_gate)
        {
            _visible = events.ToHashSet();
            _entrances.SetVisibleEvents(_visible);
            Changed();
            _statistics.SetVisible(_visible);
        }
    }

    private bool IsVisible(LiveMessage message) =>
        _visible == null || message.Category is not { } kind || _visible.Contains(kind);

    /// <summary>更新超出回看范围后仍要保留的未读事件类型。</summary>
    /// <param name="events">礼物、醒目留言及大航海购买和续费中需要保留的事件。</param>
    public void SetRetainedEvents(IEnumerable<LiveEventKind> events)
    {
        lock (_gate)
        {
            if (_retained.Configure(events, Rows))
            {
                Changed();
            }
        }
    }

    /// <summary>修改当前房间内一条记录的置顶状态。</summary>
    /// <param name="entry">属于本时间线的原始记录。</param>
    /// <param name="pinned">是否置顶。</param>
    /// <returns>达到目标状态时返回真。记录失效、编号冲突或置顶已满时返回假。</returns>
    public bool SetPinned(TimelineEntry entry, bool pinned)
    {
        lock (_gate)
        {
            if (!CanEdit(entry) || _identifiers.IsRecalled(entry.Message.Id))
            {
                return false;
            }

            if ((entry.PinOrder > 0) == pinned)
            {
                return true;
            }

            if (pinned)
            {
                if (HasConflictingEntry(entry) || !_pins.TryAdd(entry))
                {
                    return false;
                }
            }
            else
            {
                _pins.Remove(entry);
            }

            Changed();
            return true;
        }
    }

    private bool CanEdit(TimelineEntry? entry) =>
        entry is { IsInvalidated: false } && ReferenceEquals(entry.TimelineKey, _timelineKey);

    private bool HasConflictingEntry(TimelineEntry entry)
    {
        // 暂停时仍可置顶已离开回看窗口的行，但不能覆盖重发或订正后的同编号记录。
        if (entry.Message.Id is not { Length: > 0 } id)
        {
            return false;
        }

        return _pins.Find(id) != null
            || _retained.Find(id) is { } saved && !ReferenceEquals(saved, entry)
            || _history.Find(id) is { } current && !ReferenceEquals(current.Value, entry);
    }

    private void Invalidate(TimelineEntry entry)
    {
        entry.IsInvalidated = true;
        _retained.Remove(entry);
        _pins.Remove(entry);
    }

    /// <summary>更新一条记录的已读标记及对应的未读保留状态。</summary>
    /// <param name="entry">要处理的原始记录。</param>
    /// <param name="read">是否标记已读。</param>
    public void SetRead(TimelineEntry entry, bool read)
    {
        lock (_gate)
        {
            if (SetReadCore(entry, read))
            {
                Changed();
            }
        }
    }

    /// <summary>批量标记已读，整个操作最多触发一次版本变化。</summary>
    /// <param name="entries">当前房间内的原始记录。</param>
    public void MarkRead(IEnumerable<TimelineEntry> entries)
    {
        lock (_gate)
        {
            bool changed = false;
            foreach (TimelineEntry entry in entries)
            {
                changed |= SetReadCore(entry, true);
            }

            if (changed)
            {
                Changed();
            }
        }
    }

    private bool SetReadCore(TimelineEntry entry, bool read)
    {
        if (!CanEdit(entry) || entry.IsMarkedRead == read)
        {
            return false;
        }

        string? id = entry.Message.Id;
        if (!read && _identifiers.IsRecalled(id))
        {
            return false;
        }

        entry.IsMarkedRead = read;
        if (entry.Message.Event == LiveEventKind.Guard && id != null)
        {
            _identifiers.SetPurchaseRead(id, entry, read);
        }

        if (entry.WasRetained)
        {
            if (!read)
            {
                _retained.Add(entry);
            }
            else if (_retained.Remove(entry) && !string.IsNullOrEmpty(id))
            {
                _identifiers.Remember(id);
            }
        }

        return true;
    }

    /// <summary>判断事件是否只更新统计快照。</summary>
    /// <param name="kind">事件类型。</param>
    /// <returns>属于统计栏或高能榜时返回真。</returns>
    public static bool IsStatistic(LiveEventKind kind) => kind is LiveEventKind.Online or LiveEventKind.Watched
        or LiveEventKind.LikeCount or LiveEventKind.HighEnergy or LiveEventKind.Rank
        or LiveEventKind.Followers or LiveEventKind.FanClub;

    /// <summary>查询已订阅但尚未收到数据的统计项。</summary>
    /// <returns>需要在进入房间时补齐的事件类型。</returns>
    public LiveEventKind[] MissingStatistics()
    {
        lock (_gate)
        {
            return _statistics.Missing();
        }
    }

    /// <summary>用初始查询结果补齐统计，保留查询期间已到达的推送值。</summary>
    /// <param name="values">统计项与展示文本。</param>
    public void SeedStatistics(IReadOnlyDictionary<LiveEventKind, string> values)
    {
        lock (_gate)
        {
            _statistics.Seed(values);
        }
    }

    /// <summary>读取已启用的房间统计。</summary>
    /// <returns>可在锁外使用的统计值副本。</returns>
    public Dictionary<LiveEventKind, string> ReadStatistics()
    {
        lock (_gate)
        {
            return _statistics.Read();
        }
    }

    /// <summary>读取最近有效的高能榜。</summary>
    /// <returns>按名次排序的快照，未订阅或尚无数据时为空。</returns>
    public IReadOnlyList<RankEntry> ReadRanking()
    {
        lock (_gate)
        {
            return _statistics.ReadRanking();
        }
    }

    /// <summary>读取近期被撤回的普通弹幕编号，供暂停中的列表同步移除。</summary>
    /// <returns>当前撤回记录的副本。</returns>
    public HashSet<string> ReadRecalledIds()
    {
        lock (_gate)
        {
            return _identifiers.ReadRecalled();
        }
    }

    /// <summary>清空房间统计、高能榜及短期进场状态，保留回看历史。</summary>
    public void ClearStatistics()
    {
        lock (_gate)
        {
            _entrances.Clear();
            _statistics.Clear();
        }
    }

    /// <summary>处理一条原始事件，完成去重、订正、撤回和回看记录更新。</summary>
    /// <param name="message">当前房间收到的消息。</param>
    public void Accept(LiveMessage message)
    {
        if (message.Event == LiveEventKind.RoomChange)
        {
            return;
        }

        lock (_gate)
        {
            _received++;
            if (!AcceptLiveState(message.Event))
            {
                return;
            }

            if (message.Kind == MessageKind.Statistic)
            {
                _statistics.Accept(message);
                return;
            }

            LiveMessage? display = message.Kind switch
            {
                MessageKind.SuperChatDelete => SuperChatRecall(message),
                MessageKind.ChatRecall => ChatRecall(message),
                _ => message
            };
            if (display != null)
            {
                AcceptMessage(display);
            }
        }
    }

    private bool AcceptLiveState(LiveEventKind? kind)
    {
        if (kind is not (LiveEventKind.LiveStart or LiveEventKind.LiveEnd or LiveEventKind.CutOff))
        {
            return true;
        }

        bool live = kind == LiveEventKind.LiveStart;
        if (_live == live && kind != LiveEventKind.CutOff)
        {
            return false;
        }

        _live = live;
        return true;
    }

    private LiveMessage? SuperChatRecall(LiveMessage message)
    {
        if (_visible?.Contains(LiveEventKind.SuperChatRecall) != true || message.Id is not { Length: > 0 } target)
        {
            return null;
        }

        // SC 撤回是独立的通知，原留言仍可阅读、置顶和标记已读。
        LiveMessage? original = (_pins.Find(target) ?? _retained.Find(target)
            ?? _history.Find(target)?.Value)?.Message;
        if (original != null && original.Kind != MessageKind.SuperChat)
        {
            return null;
        }

        string number = target.StartsWith("sc-", StringComparison.Ordinal) ? target[3..] : target;
        string name = original?.IsAnonymous == true ? "匿名用户" : original?.Nickname ?? "";
        string text = original == null ? $"醒目留言已撤回（编号 {number}）" : $"醒目留言已撤回「{original.Text}」";
        return new LiveMessage(MessageKind.Interaction, name, text, message.SentAt, $"recall-{target}",
            UserId: original is { IsAnonymous: false } ? original.UserId : 0)
        {
            Event = LiveEventKind.SuperChatRecall,
            IsAnonymous = original?.IsAnonymous == true,
            TextWithoutNames = original?.TextWithoutNames is { } safe ? $"醒目留言已撤回「{safe}」" : null
        };
    }

    private LiveMessage? ChatRecall(LiveMessage message)
    {
        if (message.Id is { Length: > 0 } id)
        {
            LinkedListNode<TimelineEntry>? node = _history.Find(id);

            TimelineEntry? original = node?.Value ?? _retained.Find(id) ?? _pins.Find(id);
            if (original != null && original.Message.Kind != MessageKind.Chat)
            {
                return null;
            }

            // 暂停阅读的窗口可能仍在展示已经超出回看容量的消息。
            if (!_identifiers.Recall(id))
            {
                return null;
            }

            if (node != null)
            {
                _history.Remove(node);
            }

            if (original != null)
            {
                Invalidate(original);
            }

            Changed();
            if (original == null)
            {
                return null;
            }
        }

        if (_visible?.Contains(LiveEventKind.Recall) != true)
        {
            return null;
        }

        return new LiveMessage(MessageKind.Interaction, "", "收到弹幕撤回通知", message.SentAt)
        {
            Event = LiveEventKind.Recall
        };
    }

    private void AcceptMessage(LiveMessage message)
    {
        string? id = message.Id;
        if (_identifiers.IsRecalled(id))
        {
            return;
        }

        bool retain = _retained.Enabled(message);
        bool upgraded = false;
        bool markedRead = false;
        long pinOrder = 0;

        // 先收到购买通知时，后到的明确续费通知继承原记录的已读、置顶和保护状态。
        if (message.Event == LiveEventKind.GuardRenew && !string.IsNullOrEmpty(id))
        {
            upgraded = _identifiers.TakePurchase(id, out TimelineEntry? purchase, out markedRead);
            LinkedListNode<TimelineEntry>? recent = _history.Find(id);
            TimelineEntry? prior = _retained.Find(id) ?? _pins.Find(id) ?? recent?.Value ?? purchase;
            if (prior != null)
            {
                if (prior.Message.Event != LiveEventKind.Guard)
                {
                    return;
                }

                upgraded = true;
                markedRead = prior.IsMarkedRead;
                pinOrder = prior.PinOrder;
                retain |= prior.RetainIfRenewed;
                if (recent != null)
                {
                    _history.Remove(recent);
                }
                Invalidate(prior);
                Changed();
            }
        }

        // 关闭的普通互动不挤占弹幕历史。受保护的大航海记录在重新开启显示后仍可回看。
        bool hidden = !retain && (message.Kind == MessageKind.Interaction || message.Event == LiveEventKind.Mirror)
            && !IsVisible(message);
        if (hidden && pinOrder == 0)
        {
            if (message.Event == LiveEventKind.GuardRenew && id != null)
            {
                _identifiers.Remember(id);
            }

            return;
        }

        if (!string.IsNullOrEmpty(id))
        {
            if (_history.Find(id) != null || _retained.Find(id) != null || _pins.Find(id) != null)
            {
                return;
            }

            if (!_identifiers.Remember(id) && !upgraded)
            {
                return;
            }
        }

        TimelineEntry entry = new(_sequence + 1, WithGuardIcon(message))
        {
            TimelineKey = _timelineKey,
            IsMarkedRead = markedRead
        };
        if (entry.IsEntrance && !AcceptEntrance(ref entry, ref pinOrder))
        {
            return;
        }

        Append(entry, hidden, pinOrder, retain);
    }

    private LiveMessage WithGuardIcon(LiveMessage message)
    {
        if (message.Medal is not { GuardLevel: >= 1 and <= 3 } medal)
        {
            return message;
        }

        if (medal.GuardIcon is { Length: > 0 } icon)
        {
            _guardIcons[medal.GuardLevel] = icon;
        }
        else if (_guardIcons[medal.GuardLevel] is { } remembered)
        {
            return message with { Medal = medal with { GuardIcon = remembered } };
        }

        return message;
    }

    private bool AcceptEntrance(ref TimelineEntry entry, ref long pinOrder)
    {
        bool accept = _entrances.Accept(entry, out long paired);
        if (paired == 0)
        {
            return accept;
        }

        LinkedListNode<TimelineEntry>? node = Rows.Last;
        while (node != null && node.Value.Sequence > paired)
        {
            node = node.Previous;
        }

        if (node?.Value.Sequence != paired)
        {
            node = null;
        }

        TimelineEntry? prior = node?.Value ?? _pins.Find(paired);
        if (prior == null)
        {
            return accept;
        }

        if (!accept)
        {
            // 特效先到，后续普通进场可能带有完整昵称。原地订正，不让旧提示跳回顶部或重新计时。
            TimelineEntry corrected = CompleteEntranceName(prior, entry.Message.Nickname);
            if (!ReferenceEquals(corrected, prior))
            {
                if (node != null)
                {
                    node.Value = corrected;
                }
                long order = prior.PinOrder;
                Invalidate(prior);
                if (order > 0)
                {
                    _pins.Restore(corrected, order);
                }
                Changed(order > 0);
            }
            return false;
        }

        entry = CompleteEntranceName(entry, prior.Message.Nickname);
        if (node != null)
        {
            _history.Remove(node);
        }

        entry.IsMarkedRead = prior.IsMarkedRead;
        pinOrder = prior.PinOrder;
        Invalidate(prior);
        return true;
    }

    private TimelineEntry CompleteEntranceName(TimelineEntry source, string candidate)
    {
        string name = SenderName.Complete(source.Message.Nickname, candidate);
        if (name == source.Message.Nickname)
        {
            return source;
        }

        TimelineEntry result = new(source.Sequence, source.Message with { Nickname = name })
        {
            TimelineKey = _timelineKey,
            IsMarkedRead = source.IsMarkedRead
        };
        _entrances.CorrectRecentName(result);
        return result;
    }

    private void Append(TimelineEntry entry, bool hidden, long pinOrder, bool retain)
    {
        _sequence = entry.Sequence;
        bool changedOthers = !entry.IsEntrance || pinOrder != 0;
        if (!hidden)
        {
            changedOthers |= _history.Append(entry, _capacity);
        }

        if (pinOrder != 0)
        {
            _pins.Restore(entry, pinOrder);
        }

        if (entry.Message.Event == LiveEventKind.Guard && entry.Message.Id is { Length: > 0 } id)
        {
            _identifiers.TrackPurchase(id, entry);
        }

        if (retain)
        {
            _retained.Add(entry);
        }

        Changed(changedOthers);
    }

    /// <summary>按到达顺序读取回看和重要未读，不额外补入已离开回看范围的置顶。</summary>
    /// <param name="kind">只选择指定大类，留空时不限制。</param>
    /// <param name="includeEntrances">是否包含进场。</param>
    /// <returns>可见记录的有序快照。</returns>
    public TimelineEntry[] Read(MessageKind? kind = null, bool includeEntrances = true)
    {
        lock (_gate)
        {
            if (kind == null && includeEntrances && _visible == null && !_retained.HasPending
                && Rows.Count == _history.Count)
            {
                return Rows.ToArray();
            }

            return _retained.WithRecent(Rows).Where(e => (includeEntrances || !e.IsEntrance)
                && (kind == null || e.Message.Kind == kind) && IsVisible(e.Message)
                && (_history.IsRecent(e) || Protected(e, false) || kind != null && _history.IsInCategory(e))).ToArray();
        }
    }

    /// <summary>读取可见的置顶记录。</summary>
    /// <returns>最近置顶的记录排在前面。</returns>
    public TimelineEntry[] ReadPinned()
    {
        lock (_gate)
        {
            return _pins.Entries.Where(e => IsVisible(e.Message)).OrderByDescending(e => e.PinOrder).ToArray();
        }
    }

    /// <summary>将置顶、重要未读和最近记录按原始顺序去重合并。</summary>
    /// <returns>每条可见记录只出现一次的快照。</returns>
    public TimelineEntry[] ReadWithPins()
    {
        lock (_gate)
        {
            return Entries(true).Where(entry => IsVisible(entry.Message)
                && (_history.IsRecent(entry) || Protected(entry, true))).ToArray();
        }
    }

    /// <summary>将可见记录复制到可复用的列表，供界面在锁外进行筛选和计数。</summary>
    /// <param name="destination">先清空再填充的目标列表。</param>
    /// <param name="includePins">是否额外补入回看范围外的置顶。</param>
    /// <param name="ranges">需要独立列表时传入可复用范围，同时取出各列表的去重并集。</param>
    public void CopyVisibleTo(List<TimelineEntry> destination, bool includePins, HistoryRanges? ranges = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Clear();
        lock (_gate)
        {
            if (ranges != null)
            {
                _history.CopyRanges(ranges);
            }
            destination.EnsureCapacity(ranges == null ? _history.Count : Rows.Count);
            if (!_retained.HasPending && (!includePins || !_pins.Any))
            {
                // 普通滚动列表直接使用链表的值类型枚举器，不分配合并迭代器。
                foreach (TimelineEntry entry in Rows)
                {
                    if ((ranges != null || _history.IsRecent(entry)) && IsVisible(entry.Message))
                    {
                        destination.Add(entry);
                    }
                }

                return;
            }

            foreach (TimelineEntry entry in Entries(includePins))
            {
                if (!IsVisible(entry.Message))
                {
                    continue;
                }
                if (!_history.IsRecent(entry))
                {
                    if (Protected(entry, includePins))
                    {
                        ranges?.Protect(entry.Sequence);
                    }
                    else if (ranges == null)
                    {
                        continue;
                    }
                }
                destination.Add(entry);
            }
        }
    }

    private bool Protected(TimelineEntry entry, bool includePins) =>
        includePins && entry.PinOrder != 0
        || entry.WasRetained && !entry.IsMarkedRead && _retained.Enabled(entry.Message);

    private IEnumerable<TimelineEntry> Entries(bool includePins)
    {
        IEnumerable<TimelineEntry> rows = _retained.WithRecent(Rows);
        return includePins && _pins.Any ? _pins.Merge(rows) : rows;
    }
}
