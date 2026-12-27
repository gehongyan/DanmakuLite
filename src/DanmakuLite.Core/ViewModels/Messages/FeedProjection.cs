using System.Numerics;
using System.Runtime.CompilerServices;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.ViewModels.Messages;

// 仅在界面线程使用。每次刷新从时间线取一份快照，各面板和角标共享同一组 ChatLine。
internal sealed class FeedProjection
{
    private readonly ConditionalWeakTable<TimelineEntry, ChatLine> _lines = new();
    private readonly List<TimelineEntry> _snapshot = [];
    private readonly int[] _counts = new int[32];
    private long _revision = -1;

    internal MessageTimeline Timeline { get; private set; } = new();
    internal FeedSubscriptions Subscriptions { get; } = new();
    internal long AnchorId { get; private set; }
    internal FeedGroup? Filter { get; set; }
    internal int TotalUnread { get; private set; }
    internal int Waiting { get; private set; }

    internal void Attach(MessageTimeline timeline, long anchorId)
    {
        AnchorId = anchorId;
        Timeline = timeline;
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

    internal void MarkRead(FeedGroup groups)
    {
        // 只处理点击时的快照。其他分类和之后到达的消息不受影响。
        List<ChatLine> pending = [];
        Timeline.CopyVisibleTo(_snapshot, Subscriptions.ShowPins);
        foreach (TimelineEntry entry in _snapshot)
        {
            if ((groups & Subscriptions.Route(entry.Message.Category)) == 0)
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
        bool showPreview = !split && Filter == null;
        long revision = showPreview && Subscriptions.SilentEntrances ? Timeline.NonEntranceRevision : Timeline.Revision;
        if (revision == _revision)
        {
            return false;
        }

        _revision = revision;

        foreach (PaneFeed pane in panes)
        {
            pane.BeginSnapshot();
        }

        Array.Clear(_counts);
        TotalUnread = Waiting = 0;
        Timeline.CopyVisibleTo(_snapshot, Subscriptions.ShowPins);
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

                Distribute(panes, route, line, previewOnly, displaying);
            }

            if (IsPending(line))
            {
                CountUnread(route);
            }
        }

        _snapshot.Clear();
        return true;
    }

    private void Distribute(PaneFeed[] panes, FeedGroup route, ChatLine line, bool previewOnly, bool displaying)
    {
        bool waiting = false;
        bool pinned = Subscriptions.ShowPins && line.IsPinned;
        bool include = !previewOnly && (!Subscriptions.OnlyUnread || IsPending(line));
        foreach (PaneFeed pane in panes)
        {
            if ((pane.Groups & route) == 0)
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
            return;
        }

        foreach (PaneFeed pane in panes)
        {
            if ((pane.Groups & route) != 0)
            {
                pane.UnreadCount++;
            }
        }
    }

    private void CountUnread(FeedGroup route)
    {
        TotalUnread++;
        for (uint bits = (uint)route; bits != 0; bits &= bits - 1)
        {
            _counts[BitOperations.TrailingZeroCount(bits)]++;
        }
    }
}
