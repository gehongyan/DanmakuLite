namespace DanmakuLite.Bilibili.Api;

/// <summary>为选房页提供关注列表和全站直播搜索。</summary>
public interface IRoomDirectory
{
    /// <summary>获取当前账号的关注列表。</summary>
    /// <param name="page">从一开始的页码。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>指定页和可用的在播总数。</returns>
    public Task<RoomPage> GetFollowingPageAsync(int page, CancellationToken ct);
    /// <summary>按关键词搜索直播间。</summary>
    /// <param name="keyword">直播间或主播关键词。</param>
    /// <param name="page">从一开始的页码。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>指定页与后续页标识。</returns>
    public Task<RoomPage> SearchRoomsAsync(string keyword, int page, CancellationToken ct);
}
