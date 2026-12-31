using System.Numerics;
using System.Runtime.CompilerServices;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.ViewModels.Messages;

// 仅在界面线程使用。每次刷新从时间线取一份快照，各面板和角标共享同一组 ChatLine。
internal sealed class FeedProjection
{
    private readonly ConditionalWeakTable<TimelineEntry, ChatLine> _lines = new();
    private readonly List<TimelineEntry> _snapshot = [];
    private readonly int[] _counts = new int[32];
    private readonly HistoryRanges _ranges = new();
    private PaneFeed[]? _panes;
    private bool _split;
    private long _revision = -1;

    internal FeedCounters Counters { get; } = new();
    internal MessageTimeline Timeline => Counters.Timeline;
    internal FeedSubscriptions Subscriptions { get; } = new();
    internal long AnchorId { get; private set; }
    internal FeedGroup? Filter { get; set; }
    internal int TotalUnread { get; private set; }
    internal int AllTabUnread { get; private set; }
    internal int Waiting { get; private set; }

    internal void Attach(MessageTimeline timeline, long anchorId)
    {
        AnchorId = anchorId;
        Counters.Attach(timeline);
        _panes = null;
        Subscriptions.Attach(timeline);
        _lines.Clear();
        Invalidate();
    }

    internal void Invalidate() => _revision = -1;

    internal int Unread(FeedGroup group) => _counts[BitOperations.TrailingZeroCount((uint)group)];

    internal void ClearTranslations()
    {
        foreach ((_, ChatLine line) in _lines)
        {
            if (line.Translation != null)
            {
                line.SetTranslation(null);
            }
        }
    }

    internal void ToggleRead(ChatLine line)
    {
        if (!line.CanMarkRead)
        {
            return;
        }

        line.Seen = !line.IsMarkedRead;
        Timeline.SetRead(line.Entry, !line.IsMarkedRead);
        line.NotifyReadChanged();
        Invalidate();
    }

    internal string? SetPin(ChatLine line, bool pin)
    {
        if (!Subscriptions.ShowPins)
        {
            return null;
        }

        if (Timeline.SetPinned(line.Entry, pin))
        {
            line.NotifyPinChanged();
            Invalidate();
        }
        else if (pin)
        {
            return line.Entry.IsInvalidated ? "这条消息已失效"
                : $"最多可置顶 {MessageTimeline.PinLimit} 条，请先取消一些置顶";
        }
        return null;
    }

    internal LiveMessage? RecentEntrance(bool single, bool live)
    {
        if (!single || !live || Subscriptions.OnlyUnread || Filter != null)
        {
            return null;
        }

        bool enter = Subscriptions.UsesPreview(LiveEventKind.Enter);
        bool effect = Subscriptions.UsesPreview(LiveEventKind.EntryEffect);
        bool guard = Subscriptions.UsesPreview(LiveEventKind.GuardEntry);
        return enter || effect || guard
            ? Timeline.RecentEntrance(TimeSpan.FromSeconds(5), enter, effect, guard) : null;
    }

    internal void MarkRead(FeedGroup groups) => MarkRead(groups, false);

    internal void MarkAllRead() => MarkRead(FeedGroup.Messages, true);

    private void MarkRead(FeedGroup groups, bool allLists)
    {
        // 只处理点击时的快照。其他分类和之后到达的消息不受影响。
        uint scope = groups == FeedGroup.Messages ? 0 : (uint)groups;
        List<ChatLine> pending = [];
        Timeline.CopyVisibleTo(_snapshot, Subscriptions.ShowPins, _ranges);
        foreach (TimelineEntry entry in _snapshot)
        {
            if ((groups & Subscriptions.Route(entry.Message.Category)) == 0
                || !allLists && !_ranges.Includes(entry.Sequence, scope))
            {
                continue;
            }

            ChatLine line = LineFor(entry);
            if (!IsPending(line))
            {
                continue;
            }

            line.Seen = true;
            pending.Add(line);
        }

        _snapshot.Clear();
        Timeline.MarkRead(pending.Select(line => line.Entry));
        foreach (ChatLine line in pending)
        {
            line.NotifyReadChanged();
        }
    }

    private ChatLine LineFor(TimelineEntry entry)
    {
        // 弱键让被时间线淘汰的消息和译文一起释放。
        ChatLine line = _lines.GetOrAdd(entry, static (item, id) => new ChatLine(item, id), AnchorId);
        line.ReadMode = entry.Message.Category is { } kind ? Subscriptions.ModeFor(kind) : ReadMode.OnDisplay;
        return line;
    }

    // 筛选只改变待处理范围。被隐藏的即读消息保留原状态，批量已读也不能误处理它们。
    private bool IsPending(ChatLine line) =>
        line.IsUnread && (!Subscriptions.OnlyUnread || line.CanMarkRead);

    internal bool Refresh(PaneFeed[] panes, bool split, LiveMessage? preview, bool displaying)
    {
        if (_split != split || !ReferenceEquals(_panes, panes))
        {
            _panes = panes;
            _split = split;
            // 已保存布局之外，空间不足时可能临时合并几个面板。仅切换布局时更新额外范围。
            uint[] active = split ? Array.ConvertAll(panes, pane => (uint)(pane.Groups & FeedGroup.Messages)) : [];
            Timeline.SetActiveHistoryPanels(active);
            Invalidate();
        }
        // 在读取版本之前取水位，不能把快照完成后才到达的消息也计为已同步。
        long sequence = Timeline.LastSequence;
        bool showPreview = !split && Filter == null;
        long revision = showPreview && Subscriptions.SilentEntrances ? Timeline.NonEntranceRevision : Timeline.Revision;
        if (revision == _revision)
        {
            Counters.Synchronized(sequence, 0);
            return false;
        }

        _revision = revision;

        foreach (PaneFeed pane in panes)
        {
            pane.BeginSnapshot();
        }

        Array.Clear(_counts);
        TotalUnread = AllTabUnread = Waiting = 0;
        Timeline.CopyVisibleTo(_snapshot, Subscriptions.ShowPins, _ranges);
        int displayed = 0;
        FeedGroup selected = Filter ?? FeedGroup.Messages;
        foreach (TimelineEntry entry in _snapshot)
        {
            FeedGroup route = Subscriptions.Route(entry.Message.Category);
            if (route == FeedGroup.None)
            {
                continue;
            }

            ChatLine line = LineFor(entry);
            if ((selected & route) != 0)
            {
                bool previewOnly = showPreview && !Subscriptions.OnlyUnread && line.IsEntrance && !line.CanMarkRead;
                if (previewOnly && displaying && ReferenceEquals(preview, entry.Message))
                {
                    line.Seen = true;
                }

                bool shown = Distribute(panes, route, line, previewOnly, displaying);
                if (shown && !line.WasDisplayed)
                {
                    line.WasDisplayed = true;
                    displayed++;
                }
            }

            if (IsPending(line))
            {
                CountUnread(route, line.Sequence);
            }
        }

        _snapshot.Clear();
        Counters.Synchronized(sequence, displayed);
        return true;
    }

    private bool Distribute(PaneFeed[] panes, FeedGroup route, ChatLine line, bool previewOnly, bool displaying)
    {
        bool shown = false;
        bool waiting = false;
        bool pinned = Subscriptions.ShowPins && line.IsPinned;
        bool include = !previewOnly && (!Subscriptions.OnlyUnread || IsPending(line));
        foreach (PaneFeed pane in panes)
        {
            if (!InPane(pane, route, line.Sequence))
            {
                continue;
            }

            if (pinned)
            {
                pane.Pinned.Add(line);
            }

            if (!include)
            {
                continue;
            }

            shown |= displaying && !pane.Paused;
            pane.Snapshot.Add(line);
            waiting |= pane.IsWaiting(line);
            if (!Subscriptions.OnlyUnread && displaying && !pane.Paused)
            {
                line.Seen = true;
            }
        }

        // 同一事件可能同时在多个面板中显示。等所有面板处理完再计算共享已读状态。
        if (waiting)
        {
            Waiting++;
        }

        if (!IsPending(line))
        {
            return shown;
        }

        foreach (PaneFeed pane in panes)
        {
            if (InPane(pane, route, line.Sequence))
            {
                pane.UnreadCount++;
            }
        }
        return shown;
    }

    private bool InPane(PaneFeed pane, FeedGroup route, long sequence)
    {
        FeedGroup scope = _split ? pane.Groups : Filter ?? FeedGroup.None;
        return (pane.Groups & route) != 0 && _ranges.Includes(sequence, (uint)scope);
    }

    private void CountUnread(FeedGroup route, long sequence)
    {
        // 标题栏的全部已读覆盖所有列表。单栏「全部」的角标只包含该标签里能找到的消息。
        TotalUnread++;
        if (_ranges.Includes(sequence))
        {
            AllTabUnread++;
        }
        for (uint bits = (uint)route; bits != 0; bits &= bits - 1)
        {
            int index = BitOperations.TrailingZeroCount(bits);
            if (_ranges.Includes(sequence, 1u << index))
            {
                _counts[index]++;
            }
        }
    }
}
