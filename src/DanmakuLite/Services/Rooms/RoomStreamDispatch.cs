namespace DanmakuLite.Services.Rooms;

// 每次握手都建立独立的派发对象。只有连接状态和资料变化回到 UI 线程，弹幕直接写入时间线。
internal sealed class RoomStreamDispatch
{
    private readonly Action _resetRetry;
    private readonly Action<LiveMessage> _receive;
    private readonly CancellationToken _connection;
    private readonly IProgress<LiveMessage> _metadata;
    private readonly IProgress<bool> _joined;
    private Task? _listening;

    internal RoomStreamDispatch(
        Action resetRetry,
        Action connected,
        Action<LiveMessage> receive,
        Action<LiveMessage> metadata,
        CancellationToken connection)
    {
        _connection = connection;
        _resetRetry = resetRetry;
        _receive = receive;
        _metadata = new Progress<LiveMessage>(message =>
        {
            if (Active)
            {
                metadata(message);
            }
        });
        _joined = new Progress<bool>(_ =>
        {
            if (Active)
            {
                connected();
            }
        });
    }

    // 连接已结束但 UI 还没处理断线时，丢弃排队中的旧标题和握手通知。
    private bool Active => !_connection.IsCancellationRequested && _listening?.IsCompleted == false;

    internal Task ListenAsync(IRoomStream stream, long roomId)
    {
        _listening = stream.ListenAsync(roomId, Connected, Receive, _connection);
        return _listening;
    }

    private void Connected()
    {
        if (_connection.IsCancellationRequested)
        {
            return;
        }

        _resetRetry();
        _joined.Report(true);
    }

    private void Receive(LiveMessage message)
    {
        if (_connection.IsCancellationRequested)
        {
            return;
        }

        if (message.Event == LiveEventKind.RoomChange)
        {
            _metadata.Report(message);
        }
        else
        {
            _receive(message);
        }
    }
}
