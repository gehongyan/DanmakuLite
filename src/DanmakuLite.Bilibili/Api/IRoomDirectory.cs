namespace DanmakuLite.Bilibili.Api;

public interface IRoomDirectory
{
    Task<RoomPage> GetFollowingPageAsync(int page, CancellationToken ct);
    Task<RoomPage> SearchRoomsAsync(string keyword, int page, CancellationToken ct);
}
