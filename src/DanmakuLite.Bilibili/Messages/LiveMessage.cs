namespace DanmakuLite.Bilibili.Messages;

/// <summary>规范化的直播事件，供时间线和界面按类别处理。</summary>
/// <param name="Kind">决定处理路径的消息大类。</param>
/// <param name="Nickname">平台提供的显示昵称。</param>
/// <param name="Text">弹幕正文、物品名称或事件描述。</param>
/// <param name="SentAt">平台发送时间，缺失时取接收时间。</param>
/// <param name="Id">用于去重或撤回的消息键。</param>
/// <param name="Count">本次消息涉及的物品数量。</param>
/// <param name="Price">礼物标价合计或醒目留言金额，单位为元。</param>
/// <param name="UserId">消息对应的用户编号，未知时为零。</param>
public sealed record LiveMessage(
    MessageKind Kind,
    string Nickname,
    string Text,
    DateTimeOffset SentAt,
    string? Id = null,
    int Count = 1,
    decimal Price = 0,
    long UserId = 0)
{
    /// <summary>正文中可渲染的表情。</summary>
    public IReadOnlyList<ChatEmoticon>? Emoticons { get; init; }
    /// <summary>是否需要隐藏真实身份和主页入口。</summary>
    public bool IsAnonymous { get; init; }
    /// <summary>该条弹幕或醒目留言携带的房管身份、佩戴头衔及气泡。</summary>
    public ChatDecoration? Decoration { get; init; }
    /// <summary>用户消费等级，零表示没有可用等级。</summary>
    public int WealthLevel { get; init; }
    // 当前房间的身份，与佩戴的粉丝牌所属房间无关。1 总督，2 提督，3 舰长。
    /// <summary>当前直播间的大航海等级，1 为总督、2 为提督、3 为舰长。</summary>
    public int GuardLevel { get; init; }
    /// <summary>当前佩戴的粉丝牌，可能来自其他房间。</summary>
    public FanMedal? Medal { get; init; }
    /// <summary>解析器明确标注的细分事件。</summary>
    public LiveEventKind? Event { get; init; }
    /// <summary>榜单更新携带的快照，空列表表示明确清榜。</summary>
    public IReadOnlyList<RankEntry>? Ranking { get; init; }
    /// <summary>隐藏用户昵称时使用的替代事件文案。</summary>
    public string? TextWithoutNames { get; init; }
    /// <summary>房间信息变更事件中的新标题。</summary>
    public string? RoomTitle { get; init; }
    /// <summary>房间信息变更事件中的新分区。</summary>
    public string? RoomArea { get; init; }
    /// <summary>用于订阅和已读规则的事件类型，必要时从消息大类推导。</summary>
    public LiveEventKind? Category => Event ?? Kind switch
    {
        MessageKind.Chat => LiveEventKind.Chat,
        MessageKind.Gift => LiveEventKind.Gift,
        MessageKind.SuperChat => LiveEventKind.SuperChat,
        _ => null
    };
    /// <summary>当前礼物的图标地址。</summary>
    public string? GiftIconUrl { get; init; }
    /// <summary>礼物的动态 WebP 或 GIF 地址。静态图仍用于关闭动效和解码失败时回退。</summary>
    public string? GiftAnimationUrl { get; init; }
    /// <summary>盲盒礼物对应的原始盒名。</summary>
    public string? BoxName { get; init; }
    /// <summary>单个盲盒的标价，单位为元。</summary>
    public decimal? BoxUnitPrice { get; init; }
}
