namespace DanmakuLite.Models;

internal static class LiveEventOptions
{
    public static bool IsConfigurable(LiveEventKind kind) => kind != LiveEventKind.RoomChange && Enum.IsDefined(kind);
    public static bool HasReadMode(LiveEventKind kind) => IsConfigurable(kind) && !IsStatistic(kind);
    public static bool IsStatistic(LiveEventKind kind) => MessageTimeline.IsStatistic(kind);

    // 分栏路由、分类订阅和单栏筛选共用此映射。撤回提示跟随原消息分类。
    public static FeedGroup Feed(LiveEventKind kind) => kind switch
    {
        LiveEventKind.Chat or LiveEventKind.EmoticonChat or LiveEventKind.GuardChat or
            LiveEventKind.GuardEmoticonChat or LiveEventKind.Mirror or LiveEventKind.Recall => FeedGroup.Chat,
        LiveEventKind.Gift => FeedGroup.Gift,
        LiveEventKind.SuperChat or LiveEventKind.SuperChatRecall => FeedGroup.SuperChat,
        LiveEventKind.Guard or LiveEventKind.GuardRenew => FeedGroup.Guard,
        LiveEventKind.Enter or LiveEventKind.GuardEntry or LiveEventKind.EntryEffect => FeedGroup.Entrance,
        LiveEventKind.Follow or LiveEventKind.Share or LiveEventKind.Like or LiveEventKind.Mvp => FeedGroup.Interaction,
        LiveEventKind.LotteryStart or LiveEventKind.LotteryAward or LiveEventKind.RedPacketStart or
            LiveEventKind.RedPacketAward or LiveEventKind.Battle or LiveEventKind.Notice or
            LiveEventKind.Effect or LiveEventKind.Activity => FeedGroup.Activity,
        LiveEventKind.LiveStart or LiveEventKind.LiveEnd or LiveEventKind.Warning or LiveEventKind.CutOff or
            LiveEventKind.SilentOn or LiveEventKind.SilentOff or LiveEventKind.Block or LiveEventKind.AdminAdd or
            LiveEventKind.AdminRemove or LiveEventKind.AdminList => FeedGroup.Room,
        _ => FeedGroup.None
    };

    public static bool DependsOnMode(LiveEventKind kind) => IsConfigurable(kind) && !DefaultVisible(kind);

    public static bool DefaultVisible(LiveEventKind kind, string mode) =>
        mode == DisplayPreset.Streamer ? IsConfigurable(kind) : DefaultVisible(kind);

    public static bool DefaultVisible(LiveEventKind kind) => kind is
        LiveEventKind.Chat or LiveEventKind.EmoticonChat or LiveEventKind.GuardChat or LiveEventKind.GuardEmoticonChat or
        LiveEventKind.Gift or LiveEventKind.SuperChat or
        LiveEventKind.SuperChatRecall or LiveEventKind.Guard or LiveEventKind.GuardRenew or
        LiveEventKind.LotteryStart or LiveEventKind.LotteryAward or LiveEventKind.RedPacketStart or
        LiveEventKind.RedPacketAward or LiveEventKind.LiveStart or LiveEventKind.LiveEnd or
        LiveEventKind.Warning or LiveEventKind.CutOff or LiveEventKind.SilentOn or LiveEventKind.SilentOff or
        LiveEventKind.Block;

    public static string Group(LiveEventKind kind) => kind switch
    {
        LiveEventKind.Chat or LiveEventKind.EmoticonChat or LiveEventKind.GuardChat or LiveEventKind.GuardEmoticonChat or
            LiveEventKind.Gift or LiveEventKind.SuperChat or LiveEventKind.Mirror or LiveEventKind.Recall or
            LiveEventKind.SuperChatRecall => "基础消息",
        LiveEventKind.Guard or LiveEventKind.GuardRenew or LiveEventKind.Follow or
            LiveEventKind.Share or LiveEventKind.Enter or LiveEventKind.GuardEntry or LiveEventKind.EntryEffect or
            LiveEventKind.Like or LiveEventKind.Mvp => "观众互动",
        LiveEventKind.LotteryStart or LiveEventKind.LotteryAward or LiveEventKind.RedPacketStart or
            LiveEventKind.RedPacketAward or LiveEventKind.Battle or LiveEventKind.Notice or
            LiveEventKind.Effect or LiveEventKind.Activity => "活动与通知",
        LiveEventKind.LiveStart or LiveEventKind.LiveEnd or LiveEventKind.RoomChange or
            LiveEventKind.Warning or LiveEventKind.CutOff or LiveEventKind.SilentOn or
            LiveEventKind.SilentOff or LiveEventKind.Block or LiveEventKind.AdminAdd or
            LiveEventKind.AdminRemove or LiveEventKind.AdminList => "直播间动态",
        _ when IsStatistic(kind) => "直播间统计",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string Label(LiveEventKind kind) => kind switch
    {
        LiveEventKind.Chat => "普通文字弹幕",
        LiveEventKind.EmoticonChat => "普通表情包弹幕",
        LiveEventKind.GuardChat => "大航海文字弹幕",
        LiveEventKind.GuardEmoticonChat => "大航海表情包弹幕",
        LiveEventKind.Gift => "礼物",
        LiveEventKind.SuperChat => "醒目留言（SC）",
        LiveEventKind.Mirror => "跨房同步弹幕",
        LiveEventKind.Recall => "弹幕撤回提示",
        LiveEventKind.SuperChatRecall => "SC 撤回提示",
        LiveEventKind.Guard => "开通大航海",
        LiveEventKind.GuardRenew => "大航海续费",
        LiveEventKind.Follow => "关注主播",
        LiveEventKind.Share => "分享直播间",
        LiveEventKind.Enter => "普通进场",
        LiveEventKind.GuardEntry => "大航海进场",
        LiveEventKind.EntryEffect => "特殊进场",
        LiveEventKind.Like => "点赞",
        LiveEventKind.Mvp => "虚拟 MVP",
        LiveEventKind.LotteryStart => "天选开始",
        LiveEventKind.LotteryAward => "天选结果",
        LiveEventKind.RedPacketStart => "红包开始",
        LiveEventKind.RedPacketAward => "红包结果",
        LiveEventKind.Battle => "PK 对战",
        LiveEventKind.Notice => "广播通知",
        LiveEventKind.Effect => "特效弹幕",
        LiveEventKind.Activity => "活动信息",
        LiveEventKind.LiveStart => "开播",
        LiveEventKind.LiveEnd => "下播",
        LiveEventKind.RoomChange => "标题与分区变化",
        LiveEventKind.Warning => "平台警告",
        LiveEventKind.CutOff => "直播被切断",
        LiveEventKind.SilentOn => "开启发言限制",
        LiveEventKind.SilentOff => "解除发言限制",
        LiveEventKind.Block => "禁言通知",
        LiveEventKind.AdminAdd => "设立房管",
        LiveEventKind.AdminRemove => "撤销房管",
        LiveEventKind.AdminList => "房管名单变化",
        LiveEventKind.Online => "在线",
        LiveEventKind.Watched => "看过",
        LiveEventKind.LikeCount => "点赞数",
        LiveEventKind.HighEnergy => "高能用户",
        LiveEventKind.Rank => "高能榜",
        LiveEventKind.Followers => "粉丝数",
        LiveEventKind.FanClub => "粉丝团",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
