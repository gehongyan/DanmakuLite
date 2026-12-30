using DanmakuLite.Services.Accounts;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Desktop.Preview;

// 演示数据只走内存管道。外部链接和网络功能由 ClientContext 一并禁用。
internal sealed class SampleRoom(bool play) : IRoomStream, IRoomDirectory, IRoomRankSource, IAccountState
{
    internal const long First = 9_000_000_000_000_001;

    private static readonly Room[] Rooms =
    [
        new(First, First, "柚子电台", "周末听歌会 · 城市夜航", true, null) { Area = "音乐 · 电台" },
        new(First + 1, First + 1, "蓝莓汽水", "一起画一张明信片", true, null) { Area = "绘画" },
        new(First + 2, First + 2, "暮色放映室", "深夜电影推荐", false, null) { Area = "聊天" }
    ];

    internal static readonly string[] Names =
    [
        "晴川", "月光邮局", "橘子汽水", "风铃", "南风", "小满", "山间的云", "拾光", "小岛", "栗子", "千帆", "晚风"
    ];

    internal static string Host(long roomId) => Rooms.FirstOrDefault(room => room.RoomId == roomId)?.Name ?? "主播";

    private Action<LiveMessage>? _receive;

    public Account Current { get; } = new(First + 3, "体验账号", null);
    public bool Restoring => false;

    public Task<Room> GetRoomAsync(long roomId, CancellationToken token) =>
        Task.FromResult(Rooms.FirstOrDefault(room => room.RoomId == roomId) ?? Rooms[0]);

    public Task<RoomPage> GetFollowingPageAsync(int page, CancellationToken ct) =>
        Task.FromResult(new RoomPage(Rooms, false, 2));

    public Task<RoomPage> SearchRoomsAsync(string keyword, int page, CancellationToken ct) =>
        Task.FromResult(new RoomPage(Rooms.Where(room =>
            room.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || room.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)).ToArray(), false));

    public Task<RoomRankPage> GetRoomRankAsync(long roomId, long anchorId, RoomRankKind kind, int page,
        CancellationToken ct)
    {
        RankEntry[] entries = Names.Select((name, i) => new RankEntry(i + 1, name)
        {
            Score = 1790 - i * 145,
            GuardLevel = i < 1 ? 1 : i < 3 ? 2 : 3,
            AccompanyDays = kind == RoomRankKind.GuardAccompany ? 198 - i * 13 : null
        }).ToArray();
        return Task.FromResult(new RoomRankPage(entries, entries.Length, false));
    }

    public Task SendAsync(long roomId, string message, DanmakuStyle style, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _receive?.Invoke(new LiveMessage(MessageKind.Chat, Current.Name, message, DateTimeOffset.Now)
        {
            Event = LiveEventKind.Chat
        });
        return Task.CompletedTask;
    }

    public Task SendAsync(long roomId, LiveEmoticon emoticon, DanmakuStyle style, CancellationToken token) =>
        SendAsync(roomId, emoticon.Name, style, token);

    public async Task ListenAsync(long roomId, Action connected, Action<LiveMessage> receive, CancellationToken token)
    {
        _receive = receive;
        connected();
        try
        {
            for (int i = 0; i < 96; i++)
            {
                receive(SampleMessages.At(i, roomId));
            }
            receive(new LiveMessage(MessageKind.Statistic, "", "328", DateTimeOffset.Now)
            {
                Event = LiveEventKind.Online
            });

            if (!play)
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            using PeriodicTimer timer = new(TimeSpan.FromSeconds(5));
            int next = 96;
            while (await timer.WaitForNextTickAsync(token))
            {
                receive(SampleMessages.At(next++, roomId));
            }
        }
        finally
        {
            if (_receive == receive)
            {
                _receive = null;
            }
        }
    }

    public Task<IReadOnlyDictionary<LiveEventKind, string>> GetStatisticsAsync(
        long roomId, IReadOnlyCollection<LiveEventKind> missing, CancellationToken token) =>
        Task.FromResult<IReadOnlyDictionary<LiveEventKind, string>>(missing.ToDictionary(kind => kind,
            kind => kind switch
            {
                LiveEventKind.LikeCount => "2,680",
                LiveEventKind.Watched => "4,128",
                LiveEventKind.Followers => "1.6万",
                LiveEventKind.FanClub => "516",
                _ => ""
            }));
}
