namespace DanmakuLite.Bilibili.Messages;

// 新旧协议中语义相同的事件共用一个显示开关。
public enum LiveEventKind
{
    Chat,
    Gift,
    SuperChat,
    Mirror,
    Recall,
    SuperChatRecall,

    Guard,
    GuardRenew,
    Follow,
    Share,
    Enter,
    EntryEffect,
    Like,
    Mvp,

    LotteryStart,
    LotteryAward,
    RedPacketStart,
    RedPacketAward,
    Battle,
    Notice,
    Effect,
    Activity,

    LiveStart,
    LiveEnd,
    RoomChange,
    Warning,
    CutOff,
    SilentOn,
    SilentOff,
    Block,
    AdminAdd,
    AdminRemove,
    AdminList,

    Online,
    Watched,
    LikeCount,
    HighEnergy,
    Rank,
    Followers,
    FanClub,
}
