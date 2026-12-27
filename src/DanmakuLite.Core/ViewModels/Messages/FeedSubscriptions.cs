using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.ViewModels.Messages;

// 设置页原地编辑 AppSettings。把生效值独立保存，避免展示每一条消息时再次解析用户配置。
internal sealed class FeedSubscriptions
{
    private static readonly LiveEventKind[] Kinds = Enum.GetValues<LiveEventKind>()
        .Where(LiveEventOptions.IsConfigurable)
        .ToArray();
    private static readonly LiveEventKind[] Important =
    [
        LiveEventKind.Gift, LiveEventKind.SuperChat, LiveEventKind.Guard, LiveEventKind.GuardRenew
    ];

    private readonly HashSet<LiveEventKind> _visible = [];
    private readonly HashSet<LiveEventKind> _retained = [];
    private readonly Dictionary<LiveEventKind, ReadMode> _modes = [];
    private readonly Dictionary<LiveEventKind, FeedGroup> _routes = [];
    private bool _captainOnly;
    private bool _showInteractions;

    internal FeedGroup Panels { get; private set; }
    internal FeedGroup Manual { get; private set; }
    internal bool CanFilterUnread { get; private set; }
    internal bool OnlyUnread { get; set; }
    internal bool ShowPins { get; private set; }
    internal bool HasStatistics { get; private set; }
    internal bool HasRank => _visible.Contains(LiveEventKind.Rank);

    internal bool SilentEntrances { get; private set; }

    internal ReadMode ModeFor(LiveEventKind kind) => _modes.GetValueOrDefault(kind, ReadMode.OnDisplay);

    internal FeedGroup Route(LiveEventKind? kind) =>
        kind is { } key ? _routes.GetValueOrDefault(key)
        : _showInteractions ? FeedGroup.Interaction : FeedGroup.None;

    internal bool UsesPreview(LiveEventKind kind) => _visible.Contains(kind) && ModeFor(kind) != ReadMode.Manual;

    internal void Attach(MessageTimeline timeline)
    {
        timeline.SetVisibleEvents(_visible, _captainOnly);
        timeline.SetRetainedEvents(_retained);
    }

    internal (bool Messages, bool Statistics) Apply(AppSettings settings, MessageTimeline timeline)
    {
        bool visibilityChanged = _captainOnly != settings.CaptainEntriesOnly;
        _captainOnly = settings.CaptainEntriesOnly;
        bool messagesChanged = visibilityChanged || ShowPins != settings.ShowMessagePins;
        ShowPins = settings.ShowMessagePins;
        Panels = Manual = FeedGroup.None;
        CanFilterUnread = HasStatistics = _showInteractions = false;

        foreach (LiveEventKind kind in Kinds)
        {
            bool visible = settings.IsEventVisible(kind);
            bool changed = visible ? _visible.Add(kind) : _visible.Remove(kind);
            visibilityChanged |= changed;
            if (LiveEventOptions.IsStatistic(kind))
            {
                HasStatistics |= visible;
                continue;
            }

            ReadMode mode = settings.GetReadMode(kind);
            messagesChanged |= changed || mode != ModeFor(kind);
            _modes[kind] = mode;
            FeedGroup route = visible ? settings.ChatLayout.Route(kind) : FeedGroup.None;
            _routes[kind] = route;
            Panels |= route;
            _showInteractions |= visible && LiveEventOptions.Feed(kind) == FeedGroup.Interaction;
            if (mode == ReadMode.Manual)
            {
                Manual |= route;
            }

            CanFilterUnread |= visible && mode != ReadMode.Silent;
        }

        SilentEntrances = ModeFor(LiveEventKind.Enter) == ReadMode.Silent
            && ModeFor(LiveEventKind.EntryEffect) == ReadMode.Silent
            && ModeFor(LiveEventKind.GuardEntry) == ReadMode.Silent;

        // 全部静默时暂停筛选，切回有未读的模式后沿用原选择。
        bool onlyUnread = CanFilterUnread && settings.OnlyUnread;
        messagesChanged |= OnlyUnread != onlyUnread;
        OnlyUnread = onlyUnread;

        if (UpdateRetained(settings.KeepImportantUnread))
        {
            timeline.SetRetainedEvents(_retained);
            messagesChanged = true;
        }
        if (visibilityChanged)
        {
            timeline.SetVisibleEvents(_visible, _captainOnly);
        }

        return (messagesChanged, visibilityChanged);
    }

    private bool UpdateRetained(bool protect)
    {
        bool changed = false;
        foreach (LiveEventKind kind in Important)
        {
            bool keep = protect && ModeFor(kind) == ReadMode.Manual;
            changed |= keep ? _retained.Add(kind) : _retained.Remove(kind);
        }

        return changed;
    }
}
