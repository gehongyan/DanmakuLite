using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Tests.Services;

internal sealed class TestRoomRankSource : IRoomRankSource
{
    internal List<(long Room, long Anchor, RoomRankKind Kind, int Page)> Requests { get; } = [];
    internal Func<RoomRankKind, int, CancellationToken, Task<RoomRankPage>> Reply { get; set; } =
        (_, _, _) => Task.FromResult(new RoomRankPage([], 0, false));

    public Task<RoomRankPage> GetRoomRankAsync(
        long roomId,
        long anchorId,
        RoomRankKind kind,
        int page,
        CancellationToken ct)
    {
        Requests.Add((roomId, anchorId, kind, page));
        return Reply(kind, page, ct);
    }
}
