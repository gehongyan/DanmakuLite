using DanmakuLite.Desktop.Shell;
using DanmakuLite.Translation;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class FeedController
{
    internal const int IntervalMs = 80;

    private readonly FeedProjection _projection = new();
    private readonly IncomingChatTranslation _incoming = new();
    private readonly HashSet<ChatLine> _queued = [];
    private readonly Action<string> _toast;
    private readonly AppSettings _settings;
    private MessagePane[] _panes = [];
    private PaneFeed[] _feeds = [];
    private bool _split;
    private bool _live;
    private bool _displaying;
    private bool _incremental;
    private LiveMessage? _recent;

    internal FeedController(ClientContext context, DesktopActions desktop, Action<string> toast)
    {
        _settings = context.Settings;
        _toast = toast;
        _incoming.Failed += toast;
        Rows = new RowHost(context.Images, desktop, Model, ToggleRead, TogglePin);
    }

    internal ChatViewModel Model { get; } = new();
    internal RowHost Rows { get; }
    internal FeedSubscriptions Subscriptions => _projection.Subscriptions;
    internal Services.Diagnostics.FeedCounters Counters => _projection.Counters;
    internal MessageTimeline Timeline => _projection.Timeline;
    internal long AnchorId => _projection.AnchorId;
    internal bool Paused => Array.Exists(_panes, static pane => pane.Paused);
    internal bool OnlyUnread => Subscriptions.OnlyUnread;
    internal FeedGroup? Selected => _projection.Filter;
    internal int TotalUnread => _projection.TotalUnread;
    internal IReadOnlyList<MessagePane> Panes => _panes;
    internal event Action? Updated;
    internal event Action<LiveMessage?>? EntranceChanged;

    internal int Unread(FeedGroup group) =>
        group == FeedGroup.None ? _projection.AllTabUnread : _projection.Unread(group);

    internal void Attach(MessageTimeline timeline, long anchorId)
    {
        _incoming.Cancel();
        _projection.Attach(timeline, anchorId);
        foreach (MessagePane pane in _panes)
        {
            pane.Feed.Clear();
        }
        _incremental = false;
        Refresh();
        Rows.Layouts.Clear();
    }

    internal void Configure(bool compact)
    {
        StopScrolling();
        Model.ApplyDisplay(_settings, compact);
        Subscriptions.Apply(_settings, Timeline);
        Rows.Apply();
        _projection.Invalidate();
    }

    internal void SetTranslation(Func<string, CancellationToken, Task<string>>? translate, bool showOriginal)
    {
        _incoming.Configure(translate, showOriginal);
        _projection.ClearTranslations();
    }

    internal void Show(MessagePane[] panes, bool split, FeedGroup? selected)
    {
        StopScrolling();
        if (!split && _projection.Filter != selected)
        {
            // 单栏复用同一个列表。切换分类用一次重置，避免跨分类逐条删除和插入几百条历史。
            _incoming.OnFilterChanged();
            foreach (MessagePane pane in panes)
            {
                if (pane.Feed.Items.Count != 0)
                {
                    pane.Feed.Clear();
                }
            }
        }
        _panes = panes;
        _feeds = Array.ConvertAll(panes, pane => pane.Feed);
        _split = split;
        _projection.Filter = split ? null : selected;
        Invalidate();
    }

    internal void SetDisplaying(bool displaying)
    {
        if (_displaying != displaying)
        {
            _displaying = displaying;
            if (!displaying)
            {
                StopScrolling();
                _incoming.Cancel();
                _projection.ClearTranslations();
            }
            Invalidate();
        }
    }

    internal void SetLive(bool live)
    {
        _live = live;
        Invalidate();
    }

    internal void Tick()
    {
        if (_displaying)
        {
            if (_incoming.Enabled)
            {
                _ = _incoming.TickAsync(IsReading);
            }
            Refresh();
        }
    }

    private bool IsReading(ChatLine line) => _displaying && Array.Exists(_panes, pane => pane.IsReading(line));

    internal void Invalidate()
    {
        _incremental = false;
        _projection.Invalidate();
        Refresh();
    }

    private void Refresh()
    {
        LiveMessage? latest = _projection.RecentEntrance(!_split, _live);
        if (!ReferenceEquals(_recent, latest))
        {
            _recent = latest;
            EntranceChanged?.Invoke(latest);
        }
        if (!_projection.Refresh(_feeds, _split, latest, _displaying))
        {
            return;
        }

        HashSet<string>? recalled = Paused ? Timeline.ReadRecalledIds() : null;
        bool incremental = _incremental && _displaying;
        Action<ChatLine>? translate = incremental && _incoming.Enabled ? QueueOnce : null;
        foreach (MessagePane pane in _panes)
        {
            pane.Refresh(recalled, translate, OnlyUnread, _live, animate: incremental);
        }
        _queued.Clear();
        _incremental = true;
        Updated?.Invoke();
    }

    private void QueueOnce(ChatLine line)
    {
        if (_queued.Add(line))
        {
            _incoming.Enqueue(line);
        }
    }

    internal void MarkAllRead()
    {
        _projection.MarkAllRead();
        Invalidate();
    }

    internal void MarkRead(FeedGroup groups)
    {
        _projection.MarkRead(groups);
        Invalidate();
    }

    internal void TogglePause()
    {
        StopScrolling();
        bool next = !Paused;
        foreach (MessagePane pane in _panes)
        {
            pane.SetPaused(next, notify: false);
        }
        Invalidate();
    }

    private void ToggleRead(ChatLine line)
    {
        _projection.ToggleRead(line);
        Invalidate();
    }

    private void TogglePin(ChatLine line)
    {
        if (_projection.SetPin(line, !line.IsPinned) is { } error)
        {
            _toast(error);
        }
        Invalidate();
    }

    private void StopScrolling()
    {
        foreach (MessagePane pane in _panes)
        {
            pane.Viewport.StopScrolling();
        }
    }

    internal void Close()
    {
        StopScrolling();
        _incoming.Cancel();
        Rows.Layouts.Clear();
    }
}
