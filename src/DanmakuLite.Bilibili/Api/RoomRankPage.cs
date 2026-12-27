using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Api;

/// <summary>平台实际公开的一页榜单。</summary>
/// <param name="Items">本页可显示的成员，按名次排序。</param>
/// <param name="Total">平台统计人数，可能大于可显示人数。</param>
/// <param name="HasMore">是否可继续请求下一页。</param>
public sealed record RoomRankPage(IReadOnlyList<RankEntry> Items, long? Total, bool HasMore);
