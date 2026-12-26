using CommunityToolkit.Mvvm.ComponentModel;

namespace DanmakuLite.ViewModels;

public sealed class ChatLine(TimelineEntry entry) : ObservableObject
{
    private string? _translation;

    public long Sequence => entry.Sequence;
    public string? Id => entry.Message.Id;
    public MessageKind Kind => entry.Message.Kind;
    public LiveEventKind? Event => entry.Message.Event;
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
    public string Time => entry.Message.SentAt.ToLocalTime().ToString("HH:mm ");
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
