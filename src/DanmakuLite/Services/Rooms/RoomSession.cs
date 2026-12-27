using System.IO;
using System.Net.Http;
using System.Net.WebSockets;

namespace DanmakuLite.Services.Rooms;

internal sealed class RoomSession
{
    private const int InitialRetrySeconds = 3;
    private const int MaximumRetrySeconds = 90;
    private static readonly TimeSpan OfflineInterval = TimeSpan.FromMinutes(1);

    private readonly IRoomStream _stream;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly InitialRoomStatistics _statistics;
    private CancellationToken? _joined;

    public RoomSession(BilibiliClient client, Room room, MessageTimeline? timeline = null)
        : this(new BilibiliRoomStream(client), room, Task.Delay, timeline)
    {
    }

    internal RoomSession(
        IRoomStream stream,
        Room room,
        Func<TimeSpan, CancellationToken, Task> delay,
        MessageTimeline? timeline = null)
    {
        _stream = stream;
        _delay = delay;
        Room = room;
        Timeline = timeline ?? new MessageTimeline();
        _statistics = new InitialRoomStatistics(Timeline);
    }

    public Room Room { get; private set; }
    public MessageTimeline Timeline { get; }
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

    public async Task RunAsync(
        Action<RoomConnectionStatus> notify,
        CancellationToken token,
        Action<Room>? roomChanged = null)
    {
        int retrySeconds = InitialRetrySeconds;
        bool refresh = false;
        while (!token.IsCancellationRequested)
        {
            bool ended = false;
            try
            {
                if (refresh) await RefreshRoomAsync(token);
                refresh = true;
                if (!Room.IsLive)
                {
                    notify(new(RoomConnectionState.Offline));
                    await _delay(OfflineInterval, token);
                    continue;
                }

                notify(new(RoomConnectionState.Connecting));
                await ListenAsync(notify, roomChanged, () => retrySeconds = InitialRetrySeconds, token);
                token.ThrowIfCancellationRequested();

                // 正常结束表示下播或被切断，下一次查询再确认是否重新开播。
                Room = Room with { IsLive = false };
                ended = true;
            }
            catch (Exception error) when (!token.IsCancellationRequested && IsTransient(error))
            {
                // 只重试传输失败，平台拒绝或凭据过期交给窗口处理。
            }
            finally
            {
                // 重新登录或手动重连会复用时间线。旧连接的结束回调不能清空新连接的状态。
                if (!token.IsCancellationRequested) Timeline.ClearStatistics();
            }

            token.ThrowIfCancellationRequested();
            notify(ended
                ? new(RoomConnectionState.Offline)
                : new(RoomConnectionState.Disconnected, retrySeconds));
            await _delay(TimeSpan.FromSeconds(retrySeconds), token);
            retrySeconds = Math.Min(MaximumRetrySeconds, retrySeconds * 2);
        }
    }

    private static bool IsTransient(Exception error) =>
        error is WebSocketException or HttpRequestException or TimeoutException or OperationCanceledException or IOException;

    private async Task RefreshRoomAsync(CancellationToken token)
    {
        Room refreshed = await _stream.GetRoomAsync(Room.RoomId, token);
        token.ThrowIfCancellationRequested();

        if (refreshed.IsLive != Room.IsLive)
        {
            string text = refreshed.IsLive ? "主播已开播" : "直播已结束";
            Timeline.Accept(new LiveMessage(MessageKind.Interaction, "", text, DateTimeOffset.Now)
            {
                Event = refreshed.IsLive ? LiveEventKind.LiveStart : LiveEventKind.LiveEnd
            });
        }

        Room = refreshed;
    }

    private async Task ListenAsync(
        Action<RoomConnectionStatus> notify,
        Action<Room>? roomChanged,
        Action resetRetry,
        CancellationToken token)
    {
        using CancellationTokenSource scope = CancellationTokenSource.CreateLinkedTokenSource(token);
        CancellationToken connection = scope.Token;
        Task? listening = null;
        bool Active() => !connection.IsCancellationRequested && listening?.IsCompleted == false;

        // 只有连接状态和房间资料切回窗口线程，普通消息仍直接写入时间线。
        IProgress<LiveMessage> metadata = new Progress<LiveMessage>(message =>
        {
            if (!Active()) return;
            Room previous = Room;
            Receive(message);
            if (!ReferenceEquals(previous, Room)) roomChanged?.Invoke(Room);
        });
        IProgress<bool> joined = new Progress<bool>(_ =>
        {
            if (!Active() || _joined == connection) return;
            _joined = connection;
            notify(new(RoomConnectionState.Connected));
            SeedMissingStatistics();
        });

        void OnConnected()
        {
            resetRetry();
            joined.Report(true);
        }

        void OnMessage(LiveMessage message)
        {
            if (connection.IsCancellationRequested) return;
            if (message.Event == LiveEventKind.RoomChange) metadata.Report(message);
            else Receive(message);
        }

        try
        {
            listening = _stream.ListenAsync(Room.RoomId, OnConnected, OnMessage, connection);
            await listening;
        }
        finally
        {
            if (_joined == connection) _joined = null;
            scope.Cancel();
        }
    }

    internal void SeedMissingStatistics()
    {
        if (_joined is { IsCancellationRequested: false } connection)
            _ = _statistics.SeedAsync(Room, connection, _stream.GetStatisticsAsync);
    }
}
