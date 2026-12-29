using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Desktop.Tests.Themes;

internal sealed class RankPages : IRoomRankSource
{
    internal const string LongName = "榜首昵称_完整不省略_再长也会单独换行_春夏秋冬";
    internal List<(RoomRankKind Kind, int Page)> Calls { get; } = [];

    public Task<RoomRankPage> GetRoomRankAsync(long roomId, long anchorId, RoomRankKind kind, int page,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Calls.Add((kind, page));
        int start = (page - 1) * 20 + 1;
        RankEntry[] result = Enumerable.Range(start, 20).Select(number =>
            new RankEntry(number, number == 1 ? LongName : $"观众 {number}")
            {
                GuardLevel = Math.Min(3, number),
                Score = 10000 - number,
                AccompanyDays = kind == RoomRankKind.GuardAccompany ? 88 : null
            }).ToArray();
        return Task.FromResult(new RoomRankPage(result, 40, page < 2));
    }
}
