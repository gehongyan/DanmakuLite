namespace DanmakuLite.Bilibili.Api;

/// <summary>直播间列表的一页结果。</summary>
/// <param name="Items">本页的直播间。</param>
/// <param name="HasMore">是否仍可请求下一页。</param>
/// <param name="LiveCount">接口提供的在播房间总数，缺失时为空。</param>
public sealed record RoomPage(IReadOnlyList<Room> Items, bool HasMore, int? LiveCount = null);
