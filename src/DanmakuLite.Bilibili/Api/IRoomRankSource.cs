namespace DanmakuLite.Bilibili.Api;

/// <summary>按需加载直播间榜单。</summary>
public interface IRoomRankSource
{
    /// <summary>加载指定榜单的一页。</summary>
    /// <param name="roomId">正式直播间编号。</param>
    /// <param name="anchorId">主播用户编号。</param>
    /// <param name="kind">要加载的榜单。</param>
    /// <param name="page">从 1 开始的页码，房间观众只提供首屏。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>已处理匿名信息的榜单。</returns>
    Task<RoomRankPage> GetRoomRankAsync(
        long roomId,
        long anchorId,
        RoomRankKind kind,
        int page,
        CancellationToken ct);
}
