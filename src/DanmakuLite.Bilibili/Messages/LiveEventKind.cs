namespace DanmakuLite.Bilibili.Messages;

// 新旧协议中语义相同的事件共用一个显示开关。
/// <summary>用于消息订阅、分组和已读策略的事件分类。</summary>
public enum LiveEventKind
{
    /// <summary>普通文字弹幕。</summary>
    Chat,
    /// <summary>普通表情包弹幕。</summary>
    EmoticonChat,
    /// <summary>大航海文字弹幕。</summary>
    GuardChat,
    /// <summary>大航海表情包弹幕。</summary>
    GuardEmoticonChat,
    /// <summary>赠送礼物。</summary>
    Gift,
    /// <summary>醒目留言。</summary>
    SuperChat,
    /// <summary>跨房同步弹幕。</summary>
    Mirror,
    /// <summary>弹幕撤回提示。</summary>
    Recall,
    /// <summary>醒目留言撤回提示。</summary>
    SuperChatRecall,

    /// <summary>开通大航海。</summary>
    Guard,
    /// <summary>续费大航海。</summary>
    GuardRenew,
    /// <summary>关注主播。</summary>
    Follow,
    /// <summary>分享直播间。</summary>
    Share,
    /// <summary>普通进场。</summary>
    Enter,
    /// <summary>大航海进场。</summary>
    GuardEntry,
    /// <summary>特殊进场。</summary>
    EntryEffect,
    /// <summary>用户点赞。</summary>
    Like,
    /// <summary>虚拟特权。</summary>
    Mvp,

    /// <summary>天选时刻开始。</summary>
    LotteryStart,
    /// <summary>天选结束或开奖。</summary>
    LotteryAward,
    /// <summary>发放红包。</summary>
    RedPacketStart,
    /// <summary>红包开奖。</summary>
    RedPacketAward,
    /// <summary>直播间 PK。</summary>
    Battle,
    /// <summary>平台通知。</summary>
    Notice,
    /// <summary>特效弹幕。</summary>
    Effect,
    /// <summary>活动消息。</summary>
    Activity,

    /// <summary>开播。</summary>
    LiveStart,
    /// <summary>下播。</summary>
    LiveEnd,
    /// <summary>标题或分区变更，直接刷新房间信息。</summary>
    RoomChange,
    /// <summary>平台警告。</summary>
    Warning,
    /// <summary>直播切断。</summary>
    CutOff,
    /// <summary>启用发言限制。</summary>
    SilentOn,
    /// <summary>解除发言限制。</summary>
    SilentOff,
    /// <summary>用户禁言。</summary>
    Block,
    /// <summary>设置房管。</summary>
    AdminAdd,
    /// <summary>撤销房管。</summary>
    AdminRemove,
    /// <summary>房管名单更新。</summary>
    AdminList,

    /// <summary>在线人数。</summary>
    Online,
    /// <summary>观看人数。</summary>
    Watched,
    /// <summary>累计点赞数。</summary>
    LikeCount,
    /// <summary>高能用户人数。</summary>
    HighEnergy,
    /// <summary>高能榜。</summary>
    Rank,
    /// <summary>主播粉丝数。</summary>
    Followers,
    /// <summary>粉丝团人数。</summary>
    FanClub,
}
