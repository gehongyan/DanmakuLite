using CommunityToolkit.Mvvm.ComponentModel;

namespace DanmakuLite.ViewModels;

public sealed class ChatLine(TimelineEntry entry, long anchorId = 0) : ObservableObject
{
    private string? _translation;
    private bool _isExpanded;
    private IReadOnlyList<ChatLine>? _entrances;

    public long Sequence => entry.Sequence;
    public string? Id => entry.Message.Id;
    public MessageKind Kind => entry.Message.Kind;
    public LiveEventKind? Event => entry.Message.Event;
    public long EntranceGroupId => entry.EntranceGroupId;
    public bool IsEntranceGroup => entry.Entrances != null;
    public bool IsEntranceDetail => !IsEntranceGroup && Event is LiveEventKind.Enter or LiveEventKind.EntryEffect;
    public bool IsAnchor => !IsEntranceGroup && IsFromAnchor(entry.Message, anchorId);
    public int WealthLevel => IsEntranceGroup || entry.Message.IsAnonymous ? 0 : entry.Message.WealthLevel;

    // 只比较当前房间的主播与消息发送者，房管、中奖人和禁言对象都不是发起人。
    internal static bool IsFromAnchor(LiveMessage message, long anchorId) =>
        anchorId > 0 && message.UserId == anchorId && !message.IsAnonymous &&
        message.Category is LiveEventKind.Chat or LiveEventKind.Mirror or LiveEventKind.Gift or LiveEventKind.SuperChat
            or LiveEventKind.Guard or LiveEventKind.GuardRenew or LiveEventKind.Follow or LiveEventKind.Share
            or LiveEventKind.Enter or LiveEventKind.EntryEffect or LiveEventKind.Like or LiveEventKind.Mvp
            or LiveEventKind.LotteryStart or LiveEventKind.RedPacketStart or LiveEventKind.Effect or LiveEventKind.Activity;

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    // 收起时只读取摘要。展开后才为这组进场记录创建显示对象。
    public IReadOnlyList<ChatLine> Entrances => _entrances ??=
        entry.Entrances?.Select(message => new ChatLine(new TimelineEntry(0, message), anchorId)).ToArray() ?? [];
    public string EntranceNames
    {
        get
        {
            if (entry.Entrances is not { } items) return "";
            var names = items.Select(m => m.Nickname).Where(n => !string.IsNullOrWhiteSpace(n)).Take(2).ToArray();
            var preview = string.Join("、", names);
            return names.Length > 0 && entry.Message.Count > names.Length ? preview + "等" : preview;
        }
    }
    public string EntranceCount => $"{entry.Message.Count} 次";
    public string EntranceLimit => entry.Entrances is { } items && items.Count < entry.Message.Count
        ? $"仅保留最近 {items.Count} 条" : "";
    public string Nickname => !string.IsNullOrWhiteSpace(entry.Message.Nickname) ? entry.Message.Nickname :
        Kind == MessageKind.Interaction ? "" : "匿名用户";
    public string EventLabel => Event switch
    {
        LiveEventKind.Guard => "大航海",
        LiveEventKind.GuardRenew => "续费",
        LiveEventKind.Enter => "进场",
        LiveEventKind.EntryEffect => "欢迎",
        LiveEventKind.Like => "点赞",
        LiveEventKind.Follow => "关注",
        LiveEventKind.Share => "分享",
        LiveEventKind.LotteryStart or LiveEventKind.LotteryAward => "天选",
        LiveEventKind.RedPacketStart or LiveEventKind.RedPacketAward => "红包",
        LiveEventKind.Mirror => "跨房",
        LiveEventKind.Mvp => "MVP",
        LiveEventKind.Battle => "PK",
        LiveEventKind.Warning or LiveEventKind.CutOff => "提醒",
        LiveEventKind.AdminAdd or LiveEventKind.AdminList or LiveEventKind.AdminRemove => "房管",
        LiveEventKind.Recall or LiveEventKind.SuperChatRecall => "撤回",
        LiveEventKind.LiveStart or LiveEventKind.LiveEnd or LiveEventKind.RoomChange => "直播",
        _ => "通知"
    };
    public string Text => entry.Message.Text;
    public string TextWithoutNames => entry.Message.TextWithoutNames ?? Text;
    public FanMedal? Medal => entry.Message.Medal;
    public IReadOnlyList<ChatEmoticon>? Emoticons => entry.Message.Emoticons;
    public string Time => entry.Message.SentAt.ToLocalTime().ToString(IsEntranceDetail ? "HH:mm:ss " : "HH:mm ");
    public string Price => $"¥ {entry.Message.Price:0.##}";
    public string? GiftPrice => entry.Message.Price > 0 ? $"¥ {entry.Message.Price:0.###}" : null;
    public string? BoxSource => entry.Message.BoxName is { Length: > 0 } box ? $"来自 {box}" : null;
    public string? BoxPrice => entry.Message.BoxUnitPrice is > 0 and var price ? $"¥ {price:0.###}/盒" : null;
    public string Count => $"× {entry.Message.Count}";
    public string? Translation => _translation;
    public bool ShowOriginal { get; private set; }

    internal void SetTranslation(string? text, bool showOriginal = false)
    {
        ShowOriginal = showOriginal;
        SetProperty(ref _translation, text, nameof(Translation));
    }
}
