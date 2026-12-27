using System.Globalization;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DanmakuLite.ViewModels;

public sealed class ChatLine(TimelineEntry entry, long anchorId = 0) : ObservableObject
{
    private string? _translation;
    internal TimelineEntry Entry => entry;

    public long Sequence => entry.Sequence;
    public string? Id => entry.Message.Id;
    public MessageKind Kind => entry.Message.Kind;
    public LiveEventKind? Event => entry.Message.Event;
    public bool IsEntrance => entry.IsEntrance;
    public bool IsAnchor => IsFromAnchor(entry.Message, anchorId);
    public int WealthLevel => entry.Message.IsAnonymous ? 0 : entry.Message.WealthLevel;
    internal FeedGroup Group => entry.Message.Category is { } category
        ? LiveEventOptions.Feed(category) : FeedGroup.Interaction;
    internal ReadMode ReadMode { get; set; } = ReadMode.OnDisplay;
    internal bool InUnreadFilter { get; set; }
    public bool CanMarkRead => ReadMode == ReadMode.Manual || InUnreadFilter && ReadMode == ReadMode.OnDisplay;
    internal bool IsUnread => ReadMode switch
    {
        ReadMode.Silent => false,
        ReadMode.Manual => !IsMarkedRead,
        _ => !Seen && !IsMarkedRead
    };

    public bool IsMarkedRead => entry.IsMarkedRead;
    internal void NotifyReadChanged() => OnPropertyChanged(nameof(IsMarkedRead));
    public bool IsPinned => entry.PinOrder != 0;
    internal void NotifyPinChanged() => OnPropertyChanged(nameof(IsPinned));

    internal bool Seen { get; set; }

    // 只比较当前房间的主播与消息发送者，房管、中奖人和禁言对象都不是发起人。
    internal static bool IsFromAnchor(LiveMessage message, long anchorId) =>
        anchorId > 0 && message.UserId == anchorId && !message.IsAnonymous &&
        message.Category is LiveEventKind.Chat or LiveEventKind.EmoticonChat or LiveEventKind.GuardChat
            or LiveEventKind.GuardEmoticonChat or LiveEventKind.Mirror or LiveEventKind.Gift or LiveEventKind.SuperChat
            or LiveEventKind.Guard or LiveEventKind.GuardRenew or LiveEventKind.Follow or LiveEventKind.Share
            or LiveEventKind.Enter or LiveEventKind.EntryEffect or LiveEventKind.GuardEntry or LiveEventKind.Like or LiveEventKind.Mvp
            or LiveEventKind.LotteryStart or LiveEventKind.RedPacketStart or LiveEventKind.Effect or LiveEventKind.Activity;

    public string Nickname => !string.IsNullOrWhiteSpace(entry.Message.Nickname) ? entry.Message.Nickname :
        Kind == MessageKind.Interaction ? "" : "匿名用户";
    public string EventLabel => Event switch
    {
        LiveEventKind.Guard => "大航海",
        LiveEventKind.GuardRenew => "续费",
        LiveEventKind.Enter => "进场",
        LiveEventKind.EntryEffect => "欢迎",
        LiveEventKind.GuardEntry => "大航海进场",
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
        LiveEventKind.LiveStart or LiveEventKind.LiveEnd => "直播",
        _ => "通知"
    };
    public string Text => entry.Message.Text;
    public string TextWithoutNames => entry.Message.TextWithoutNames ?? Text;
    public FanMedal? Medal => entry.Message.Medal;
    public IReadOnlyList<ChatEmoticon>? Emoticons => entry.Message.Emoticons;
    public string Time => entry.Message.SentAt.ToLocalTime()
        .ToString(IsEntrance ? "HH:mm:ss " : "HH:mm ", CultureInfo.InvariantCulture);
    public string Price => $"¥ {entry.Message.Price:0.##}";
    public string? GiftIconUrl => entry.Message.GiftIconUrl;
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
