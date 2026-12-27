namespace DanmakuLite.Bilibili.Api;

/// <summary>直播间网页提供的观众及大航海榜单。</summary>
public enum RoomRankKind
{
    /// <summary>房间观众，按贡献值排序。</summary>
    Audience,
    /// <summary>大航海周榜。</summary>
    GuardWeekly,
    /// <summary>大航海月榜。</summary>
    GuardMonthly,
    /// <summary>大航海陪伴榜。</summary>
    GuardAccompany
}
