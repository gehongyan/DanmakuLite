using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using DanmakuLite.Bilibili.Protocol;

namespace DanmakuLite.Services;

internal sealed class RoomSession(BilibiliClient client, Room room, MessageTimeline? timeline = null)
{
    public Room Room { get; private set; } = room;
    public MessageTimeline Timeline { get; } = timeline ?? new();
    private CancellationToken? _joined;
    private CancellationToken? _statisticsConnection;
    private readonly HashSet<LiveEventKind> _requestedStatistics = [];
    private readonly Dictionary<LiveEventKind, string> _initialStatistics = [];
    public bool IsConnected => _joined is { IsCancellationRequested: false };
    internal event Action<LiveMessage>? EntranceReceived;

    internal void Receive(LiveMessage message)
    {
        if (message.Event == LiveEventKind.RoomChange)
        {
            // 只更新推送中实际提供的字段。标题和分区属于房间本身，不占用消息和未读名额。
            string title = string.IsNullOrWhiteSpace(message.RoomTitle) ? Room.Title : message.RoomTitle.Trim();
            string area = string.IsNullOrWhiteSpace(message.RoomArea) ? Room.Area : message.RoomArea.Trim();
            if (Room.Title != title || Room.Area != area) Room = Room with { Title = title, Area = area };
            return;
        }
        // 先核对真实推送，避免把界面关闭了进场显示误判成平台没有推送。
        if (message.Event is LiveEventKind.Enter or LiveEventKind.EntryEffect or LiveEventKind.GuardEntry)
            EntranceReceived?.Invoke(message);
        Timeline.Accept(message);
    }

    public async Task RunAsync(Action<string, string?, bool> notify, CancellationToken token,
        Action<Room>? roomChanged = null)
    {
        var socket = new DanmakuSocket();
        var backoff = 3;
        bool checkRoom = false;
        while (!token.IsCancellationRequested)
        {
            bool ended = false;
            CancellationTokenSource? statistics = null;
            try
            {
                if (checkRoom)
                {
                    var refreshed = await client.GetRoomAsync(Room.RoomId, token);
                    token.ThrowIfCancellationRequested();
                    if (refreshed.IsLive != Room.IsLive)
                        Timeline.Accept(new LiveMessage(MessageKind.Interaction, "", refreshed.IsLive ? "主播已开播" : "直播已结束",
                            DateTimeOffset.Now) { Event = refreshed.IsLive ? LiveEventKind.LiveStart : LiveEventKind.LiveEnd });
                    Room = refreshed;
                }
                checkRoom = true;
                if (!Room.IsLive)
                {
                    notify("未开播", null, false);
                    await Task.Delay(TimeSpan.FromMinutes(1), token);
                    continue;
                }

                notify("连接中", null, false);
                var connection = await client.GetDanmakuConnectionAsync(Room.RoomId, token);
                Task? listening = null;
                // 只有房间资料变化需要切回窗口线程，普通消息仍直接写入时间线。
                IProgress<LiveMessage> metadata = new Progress<LiveMessage>(message =>
                {
                    if (token.IsCancellationRequested || listening?.IsCompleted != false) return;
                    var previous = Room;
                    Receive(message);
                    if (!ReferenceEquals(previous, Room)) roomChanged?.Invoke(Room);
                });
                IProgress<bool> progress = new Progress<bool>(connected =>
                {
                    if (!connected || token.IsCancellationRequested || listening?.IsCompleted != false || statistics != null) return;
                    statistics = CancellationTokenSource.CreateLinkedTokenSource(token);
                    _joined = statistics.Token;
                    notify("直播中", null, false);
                    SeedMissingStatistics();
                });
                listening = socket.RunAsync(connection, () =>
                {
                    backoff = 3;
                    progress.Report(true);
                }, message =>
                {
                    if (message.Event == LiveEventKind.RoomChange) metadata.Report(message);
                    else Receive(message);
                }, token);
                await listening;
                token.ThrowIfCancellationRequested();
                // 正常返回意味着已收到下播或切断事件，下一次查询确认是否重新开播。
                Room = Room with { IsLive = false };
                ended = true;
            }
            catch (Exception e) when (!token.IsCancellationRequested &&
                    e is WebSocketException or HttpRequestException or TimeoutException or OperationCanceledException or IOException)
            {
                // Only transport failures are retried. A fresh ticket is obtained on each attempt.
            }
            finally
            {
                // 重新登录或手动重连会复用时间线。旧连接的结束回调不能清空新连接的状态。
                if (statistics != null)
                {
                    if (_joined == statistics.Token) _joined = null;
                    statistics.Cancel();
                    statistics.Dispose();
                }
                if (!token.IsCancellationRequested) Timeline.ClearStatistics();
            }
            token.ThrowIfCancellationRequested();
            if (ended) notify("未开播", null, false);
            else notify("已断开", $"连接中断，{backoff} 秒后重连", false);
            await Task.Delay(TimeSpan.FromSeconds(backoff), token);
            backoff = Math.Min(90, backoff * 2);
        }
    }

    internal void SeedMissingStatistics()
    {
        if (_joined is { IsCancellationRequested: false } connection)
            _ = SeedStatisticsAsync(connection, client.GetRoomStatisticsAsync);
    }

    internal async Task SeedStatisticsAsync(CancellationToken connection,
        Func<long, IReadOnlyCollection<LiveEventKind>, CancellationToken, Task<IReadOnlyDictionary<LiveEventKind, string>>> fetch)
    {
        if (!Room.IsLive || connection.IsCancellationRequested) return;
        if (_statisticsConnection != connection)
        {
            _statisticsConnection = connection;
            _requestedStatistics.Clear();
            _initialStatistics.Clear();
        }
        // 切走预设期间返回的值仍可复用。时间线只填当前开启且尚无实时值的项目。
        if (_initialStatistics.Count != 0) Timeline.SeedStatistics(_initialStatistics);
        var missing = Timeline.MissingStatistics().Where(kind =>
            (kind is LiveEventKind.LikeCount or LiveEventKind.Watched or LiveEventKind.Followers or LiveEventKind.FanClub)
            && _requestedStatistics.Add(kind)).ToArray();
        if (missing.Length == 0) return;
        try
        {
            var values = await fetch(Room.RoomId, missing, connection);
            if (connection.IsCancellationRequested || _statisticsConnection != connection) return;
            foreach (var (kind, value) in values) _initialStatistics.TryAdd(kind, value);
            Timeline.SeedStatistics(values);
        }
        catch (Exception e) when (e is BilibiliException or HttpRequestException or OperationCanceledException
            or IOException or ObjectDisposedException)
        {
            // 首屏统计不可用时继续等实时推送，不能影响弹幕连接或登录状态。
        }
    }
}
