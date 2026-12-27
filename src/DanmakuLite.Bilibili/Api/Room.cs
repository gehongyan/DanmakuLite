namespace DanmakuLite.Bilibili.Api;

/// <summary>解析短号或关注列表得到的直播间信息。</summary>
/// <param name="RoomId">实际直播间编号。</param>
/// <param name="UserId">主播用户编号。</param>
/// <param name="Name">主播昵称。</param>
/// <param name="Title">房间标题。</param>
/// <param name="IsLive">是否正在直播。</param>
/// <param name="Avatar">主播头像地址。</param>
public sealed record Room(long RoomId, long UserId, string Name, string Title, bool IsLive, string? Avatar)
{
    /// <summary>当前直播分区，未知时为空字符串。</summary>
    public string Area { get; init; } = "";
}
