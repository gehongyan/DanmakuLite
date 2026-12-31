using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Presentation;

namespace DanmakuLite.ViewModels;

/// <summary>在各个消息面板中投影同一条时间线记录，共享已读和置顶状态。</summary>
/// <param name="entry">时间线中的原始记录。</param>
/// <param name="anchorId">当前房间的主播标识，零表示未知。</param>
public sealed class ChatLine(TimelineEntry entry, long anchorId = 0) : ObservableObject
{
    private string? _translation;
    internal TimelineEntry Entry => entry;

    /// <summary>在当前时间线中递增的消息序号。</summary>
    public long Sequence => entry.Sequence;
    /// <summary>平台提供的消息标识，未提供时为空。</summary>
    public string? Id => entry.Message.Id;
    /// <summary>决定消息行模板的消息种类。</summary>
    public MessageKind Kind => entry.Message.Kind;
    /// <summary>消息携带的细分事件类型。</summary>
    public LiveEventKind? Event => entry.Message.Event;
    /// <summary>是否为进场类消息。</summary>
    public bool IsEntrance => entry.IsEntrance;
    /// <summary>能否确认此消息由本房间主播本人发起。</summary>
    public bool IsAnchor => IsFromAnchor(entry.Message, anchorId);
    /// <summary>用户消费等级，匿名或未知时为零。</summary>
    public int WealthLevel => entry.Message.IsAnonymous ? 0 : entry.Message.WealthLevel;
    internal ChatDecoration? Decoration => entry.Message.IsAnonymous ? null : entry.Message.Decoration;
    internal bool IsRoomAdmin => !IsAnchor && Decoration?.IsRoomAdmin == true;
    internal ChatTitle? Title => ChatArt.Title(Decoration?.TitleId);
    internal FeedGroup Group => entry.Message.Category is { } category
        ? LiveEventOptions.Feed(category) : FeedGroup.Interaction;
    internal ReadMode ReadMode { get; set; } = ReadMode.OnDisplay;
    /// <summary>当前视图是否提供手动标记已读的操作。</summary>
    public bool CanMarkRead => ReadMode == ReadMode.Manual;
    internal bool IsUnread => ReadMode switch
    {
        ReadMode.Silent => false,
        ReadMode.Manual => !IsMarkedRead,
        _ => !Seen && !IsMarkedRead
    };

    /// <summary>时间线记录是否已被标记为已读。</summary>
    public bool IsMarkedRead => entry.IsMarkedRead;
    internal void NotifyReadChanged() => OnPropertyChanged(nameof(IsMarkedRead));
    /// <summary>消息是否同时显示在置顶区。</summary>
    public bool IsPinned => entry.PinOrder != 0;
    internal void NotifyPinChanged() => OnPropertyChanged(nameof(IsPinned));

    internal bool Seen { get; set; }
    internal bool WasDisplayed { get; set; }

    // 只比较当前房间的主播与消息发送者，房管、中奖人和禁言对象都不是发起人。
    internal static bool IsFromAnchor(LiveMessage message, long anchorId) =>
        anchorId > 0 && message.UserId == anchorId && !message.IsAnonymous
        && message.Category is LiveEventKind.Chat or LiveEventKind.EmoticonChat or LiveEventKind.GuardChat
            or LiveEventKind.GuardEmoticonChat or LiveEventKind.Mirror or LiveEventKind.Gift or LiveEventKind.SuperChat
            or LiveEventKind.Guard or LiveEventKind.GuardRenew or LiveEventKind.Follow or LiveEventKind.Share
            or LiveEventKind.Enter
            or LiveEventKind.EntryEffect
            or LiveEventKind.GuardEntry
            or LiveEventKind.Like
            or LiveEventKind.Mvp
            or LiveEventKind.LotteryStart
            or LiveEventKind.RedPacketStart
            or LiveEventKind.Effect
            or LiveEventKind.Activity;

    /// <summary>用于显示的昵称，无发起人的互动允许留空。</summary>
    public string Nickname => !string.IsNullOrWhiteSpace(entry.Message.Nickname) ? entry.Message.Nickname
        : Kind == MessageKind.Interaction ? "" : "匿名用户";
    /// <summary>事件徽标的简短文字。</summary>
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
    /// <summary>原始消息正文。</summary>
    public string Text => entry.Message.Text;
    /// <summary>隐藏昵称时使用的正文，未提供替代内容时使用原文。</summary>
    public string TextWithoutNames => entry.Message.TextWithoutNames ?? Text;
    /// <summary>用户佩戴的粉丝团灯牌。</summary>
    public FanMedal? Medal => entry.Message.Medal;
    /// <summary>可在消息正文中替换的表情。</summary>
    public IReadOnlyList<ChatEmoticon>? Emoticons => entry.Message.Emoticons;

    // 独立表情和发送者并排，混排及双语消息保留原有行内排版。
    internal ChatEmoticon? StandaloneSticker(ChatViewModel options)
    {
        if (Kind != MessageKind.Chat || !options.ShowEmoticons || Translation != null
            || Emoticons is not { Count: > 0 } icons)
        {
            return null;
        }

        string text = options.ShowNickname ? Text : TextWithoutNames;
        for (int i = 0; i < icons.Count; i++)
        {
            if (text.Length > 0 && text == icons[i].Label)
            {
                return icons[i];
            }
        }
        return null;
    }
    /// <summary>本地发送时间，各类事件统一精确到秒。</summary>
    public string Time => entry.Message.SentAt.ToLocalTime()
        .ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    /// <summary>格式化后的醒目留言金额。</summary>
    public string Price => $"¥ {entry.Message.Price:0.##}";
    /// <summary>事件附带的礼物图片地址。</summary>
    public string? GiftIconUrl => entry.Message.GiftIconUrl;
    /// <summary>礼物动画，未提供时为空。</summary>
    public string? GiftAnimationUrl => entry.Message.GiftAnimationUrl;
    /// <summary>礼物的显示价值，未提供正金额时为空。</summary>
    public string? GiftPrice => entry.Message.Price > 0 ? $"¥ {entry.Message.Price:0.###}" : null;
    /// <summary>礼物所属的盲盒说明。</summary>
    public string? BoxSource => entry.Message.BoxName is { Length: > 0 } box ? $"来自 {box}" : null;
    /// <summary>每个盲盒的显示价格。</summary>
    public string? BoxPrice => entry.Message.BoxUnitPrice is > 0 and var price ? $"¥ {price:0.###}/盒" : null;
    /// <summary>带乘号的礼物数量。</summary>
    public string Count => $"× {entry.Message.Count}";
    /// <summary>当前消息的译文。</summary>
    public string? Translation => _translation;
    /// <summary>显示译文时是否保留原文。</summary>
    public bool ShowOriginal { get; private set; }

    internal void SetTranslation(string? text, bool showOriginal = false)
    {
        ShowOriginal = showOriginal;
        SetProperty(ref _translation, text, nameof(Translation));
    }
}
