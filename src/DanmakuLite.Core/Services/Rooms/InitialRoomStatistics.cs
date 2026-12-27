using System.IO;
using System.Net.Http;

namespace DanmakuLite.Services.Rooms;

// 由窗口线程管理。一次连接内每种可主动查询的统计项最多请求一次。
internal sealed class InitialRoomStatistics(MessageTimeline timeline)
{
    private readonly HashSet<LiveEventKind> _requested = [];
    private readonly Dictionary<LiveEventKind, string> _values = [];
    private CancellationToken? _connection;

    internal async Task SeedAsync(
        Room room,
        Func<long, IReadOnlyCollection<LiveEventKind>, CancellationToken,
            Task<IReadOnlyDictionary<LiveEventKind, string>>> fetch,
        CancellationToken connection)
    {
        if (!room.IsLive || connection.IsCancellationRequested)
        {
            return;
        }

        if (_connection != connection)
        {
            _connection = connection;
            _requested.Clear();
            _values.Clear();
        }
        // 切走预设期间返回的值仍可复用。时间线只填当前开启且尚无实时值的项目。
        if (_values.Count != 0)
        {
            timeline.SeedStatistics(_values);
        }

        LiveEventKind[] missing = timeline.MissingStatistics().Where(kind =>
            (kind is LiveEventKind.LikeCount
                or LiveEventKind.Watched
                or LiveEventKind.Followers
                or LiveEventKind.FanClub)
            && _requested.Add(kind)).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        try
        {
            IReadOnlyDictionary<LiveEventKind, string> values = await fetch(room.RoomId, missing, connection);
            if (connection.IsCancellationRequested || _connection != connection)
            {
                return;
            }

            foreach ((LiveEventKind kind, string? value) in values)
            {
                _values.TryAdd(kind, value);
            }

            timeline.SeedStatistics(values);
        }
        catch (Exception e) when (e is BilibiliException or HttpRequestException or OperationCanceledException
            or IOException or ObjectDisposedException)
        {
            // 首屏统计不可用时继续等实时推送，不能影响弹幕连接或登录状态。
        }
    }
}
