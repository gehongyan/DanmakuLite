using DanmakuLite.Models.Layout;
namespace DanmakuLite.Models.Settings;

internal static class LiveEventOptions
{
    public static bool IsConfigurable(LiveEventKind kind) => kind != LiveEventKind.RoomChange && Enum.IsDefined(kind);

    public static bool HasReadMode(LiveEventKind kind) => IsConfigurable(kind) && !IsStatistic(kind);

    public static bool IsStatistic(LiveEventKind kind) => MessageTimeline.IsStatistic(kind);

    public static bool DependsOnMode(LiveEventKind kind) => IsConfigurable(kind) && !DefaultVisible(kind);

    public static bool DefaultVisible(LiveEventKind kind, string mode) =>
        mode == DisplayPreset.Streamer ? IsConfigurable(kind) : DefaultVisible(kind);

    public static bool DefaultVisible(LiveEventKind kind) => Rule(kind)?.ViewerVisible == true;

    public static ReadMode DefaultReadMode(LiveEventKind kind, string mode) =>
        mode == DisplayPreset.Streamer ? Rule(kind)?.StreamerReadMode ?? ReadMode.Silent : ReadMode.Silent;

    public static FeedGroup Feed(LiveEventKind kind) => Rule(kind)?.Feed ?? FeedGroup.None;

    public static string Label(LiveEventKind kind) =>
        Rule(kind)?.Label ?? throw new ArgumentOutOfRangeException(nameof(kind));

    public static string Group(LiveEventKind kind) => Feed(kind) switch
    {
        FeedGroup.Chat or FeedGroup.Gift or FeedGroup.SuperChat => "基础消息",
        FeedGroup.Guard or FeedGroup.Entrance or FeedGroup.Interaction => "观众互动",
        FeedGroup.Activity => "活动与通知",
        FeedGroup.Room => "直播间动态",
        _ when kind == LiveEventKind.RoomChange => "直播间动态",
        _ when IsStatistic(kind) => "直播间统计",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // 分类、标签、分栏和设置页都使用同一个定义。统计及房间标题不进入滚动消息流。
    private static LiveEventRule? Rule(LiveEventKind kind) => kind switch
    {
        LiveEventKind.Chat => new("普通文字弹幕", FeedGroup.Chat, true, ReadMode.OnDisplay),
        LiveEventKind.EmoticonChat => new("普通表情包弹幕", FeedGroup.Chat, true, ReadMode.OnDisplay),
        LiveEventKind.GuardChat => new("大航海文字弹幕", FeedGroup.Chat, true, ReadMode.OnDisplay),
        LiveEventKind.GuardEmoticonChat => new("大航海表情包弹幕", FeedGroup.Chat, true, ReadMode.OnDisplay),
        LiveEventKind.Gift => new("礼物", FeedGroup.Gift, true, ReadMode.Manual),
        LiveEventKind.SuperChat => new("醒目留言（SC）", FeedGroup.SuperChat, true, ReadMode.Manual),
        LiveEventKind.Mirror => new("跨房同步弹幕", FeedGroup.Chat, false, ReadMode.Silent),
        LiveEventKind.Recall => new("弹幕撤回提示", FeedGroup.Chat, false, ReadMode.Silent),
        LiveEventKind.SuperChatRecall => new("SC 撤回提示", FeedGroup.SuperChat, true, ReadMode.OnDisplay),
        LiveEventKind.Guard => new("开通大航海", FeedGroup.Guard, true, ReadMode.Manual),
        LiveEventKind.GuardRenew => new("大航海续费", FeedGroup.Guard, true, ReadMode.Manual),
        LiveEventKind.Follow => new("关注主播", FeedGroup.Interaction, false, ReadMode.OnDisplay),
        LiveEventKind.Share => new("分享直播间", FeedGroup.Interaction, false, ReadMode.OnDisplay),
        LiveEventKind.Enter => new("普通进场", FeedGroup.Entrance, false, ReadMode.OnDisplay),
        LiveEventKind.GuardEntry => new("大航海进场", FeedGroup.Entrance, false, ReadMode.Manual),
        LiveEventKind.EntryEffect => new("特殊进场", FeedGroup.Entrance, false, ReadMode.OnDisplay),
        LiveEventKind.Like => new("点赞", FeedGroup.Interaction, false, ReadMode.OnDisplay),
        LiveEventKind.Mvp => new("虚拟 MVP", FeedGroup.Interaction, false, ReadMode.Silent),
        LiveEventKind.LotteryStart => new("天选开始", FeedGroup.Activity, true, ReadMode.OnDisplay),
        LiveEventKind.LotteryAward => new("天选结果", FeedGroup.Activity, true, ReadMode.OnDisplay),
        LiveEventKind.RedPacketStart => new("红包开始", FeedGroup.Activity, true, ReadMode.OnDisplay),
        LiveEventKind.RedPacketAward => new("红包结果", FeedGroup.Activity, true, ReadMode.OnDisplay),
        LiveEventKind.Battle => new("PK 对战", FeedGroup.Activity, false, ReadMode.Silent),
        LiveEventKind.Notice => new("广播通知", FeedGroup.Activity, false, ReadMode.Silent),
        LiveEventKind.Effect => new("特效弹幕", FeedGroup.Activity, false, ReadMode.Silent),
        LiveEventKind.Activity => new("活动信息", FeedGroup.Activity, false, ReadMode.Silent),
        LiveEventKind.LiveStart => new("开播", FeedGroup.Room, true, ReadMode.OnDisplay),
        LiveEventKind.LiveEnd => new("下播", FeedGroup.Room, true, ReadMode.OnDisplay),
        LiveEventKind.RoomChange => new("标题与分区变化", FeedGroup.None, false, ReadMode.Silent),
        LiveEventKind.Warning => new("平台警告", FeedGroup.Room, true, ReadMode.OnDisplay),
        LiveEventKind.CutOff => new("直播被切断", FeedGroup.Room, true, ReadMode.OnDisplay),
        LiveEventKind.SilentOn => new("开启发言限制", FeedGroup.Room, true, ReadMode.OnDisplay),
        LiveEventKind.SilentOff => new("解除发言限制", FeedGroup.Room, true, ReadMode.OnDisplay),
        LiveEventKind.Block => new("禁言通知", FeedGroup.Room, true, ReadMode.OnDisplay),
        LiveEventKind.AdminAdd => new("设立房管", FeedGroup.Room, false, ReadMode.OnDisplay),
        LiveEventKind.AdminRemove => new("撤销房管", FeedGroup.Room, false, ReadMode.OnDisplay),
        LiveEventKind.AdminList => new("房管名单变化", FeedGroup.Room, false, ReadMode.OnDisplay),
        LiveEventKind.Online => new("在线", FeedGroup.None, false, ReadMode.Silent),
        LiveEventKind.Watched => new("看过", FeedGroup.None, false, ReadMode.Silent),
        LiveEventKind.LikeCount => new("点赞数", FeedGroup.None, false, ReadMode.Silent),
        LiveEventKind.HighEnergy => new("高能用户", FeedGroup.None, false, ReadMode.Silent),
        LiveEventKind.Rank => new("高能榜", FeedGroup.None, false, ReadMode.Silent),
        LiveEventKind.Followers => new("粉丝数", FeedGroup.None, false, ReadMode.Silent),
        LiveEventKind.FanClub => new("粉丝团", FeedGroup.None, false, ReadMode.Silent),
        _ => null
    };
}
