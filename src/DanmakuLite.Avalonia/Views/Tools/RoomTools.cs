using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;
using DanmakuLite.ViewModels.Rankings;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class RoomTools(ClientContext context, DesktopActions desktop, SpeechController speech, Action toggle)
{
    private readonly RankListViewModel _audience = new(RoomRankKind.Audience);
    private readonly RankListViewModel _members = new(RoomRankKind.GuardWeekly);
    private long _room;
    private long _anchor;

    internal TranslationMode CaptionMode { get; set; }

    internal void Attach(long room, long anchor)
    {
        _room = room;
        _anchor = anchor;
        _audience.Attach(context.Rankings, room, anchor);
        _members.Attach(context.Rankings, room, anchor);
    }

    internal void Reset() => Attach(_room, _anchor);

    internal void UpdateRank(MessageTimeline timeline, bool received) =>
        _audience.SetSummary(timeline.ReadRanking(), received);

    internal void Show(FeedGroup tools)
    {
        _audience.ShowNames(context.Settings.ShowNickname);
        _members.ShowNames(context.Settings.ShowNickname);
        _ = _audience.SetVisibleAsync((tools & FeedGroup.Rank) != 0);
        _ = _members.SetVisibleAsync((tools & FeedGroup.GuardMembers) != 0);
    }

    internal Control Create(FeedGroup group) => group switch
    {
        FeedGroup.Rank => new RankPane(_audience, desktop),
        FeedGroup.GuardMembers => new RankPane(_members, desktop),
        FeedGroup.Captions => new CaptionsPane(speech, toggle, desktop, () => CaptionMode),
        _ => throw new ArgumentOutOfRangeException(nameof(group))
    };
}
