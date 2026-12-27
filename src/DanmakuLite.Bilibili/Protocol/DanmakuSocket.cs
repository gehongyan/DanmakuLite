using System.Net.WebSockets;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Protocol;

/// <summary>管理一次弹幕连接的握手、心跳和接收循环。</summary>
public sealed class DanmakuSocket
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(45);

    private readonly TimeProvider _messageClock;

    /// <summary>以系统时间记录收到弹幕的时刻。</summary>
    public DanmakuSocket() : this(TimeProvider.System) { }

    internal DanmakuSocket(TimeProvider messageClock)
    {
        ArgumentNullException.ThrowIfNull(messageClock);
        _messageClock = messageClock;
    }

    /// <summary>连接候选服务器并按接收顺序交付消息。</summary>
    /// <param name="connection">此次连接使用的房间、票据和服务器。</param>
    /// <param name="connected">连接认证成功后的回调。</param>
    /// <param name="receive">在接收线程执行的单条消息回调。</param>
    /// <param name="cancellationToken">取消本次连接的令牌。</param>
    /// <returns>收到下播或切断事件并交付整批消息后完成的任务。</returns>
    public async Task RunAsync(DanmakuConnection connection, Action connected, Action<LiveMessage> receive,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(connected);
        ArgumentNullException.ThrowIfNull(receive);
        cancellationToken.ThrowIfCancellationRequested();
        if (connection.RoomId <= 0 || connection.UserId < 0 || string.IsNullOrWhiteSpace(connection.Token))
        {
            throw new InvalidDataException("直播间连接信息不完整。");
        }

        Uri[] servers = connection.Servers.Where(DanmakuConnection.IsChatServer).Distinct().Take(3).ToArray();
        if (servers.Length == 0)
        {
            throw new InvalidDataException("暂未取得可用的直播弹幕服务。");
        }

        using HttpMessageInvoker transport = new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
        for (int i = 0; i < servers.Length; i++)
        {
            using ClientWebSocket socket = new();
            socket.Options.SetRequestHeader("Origin", "https://live.bilibili.com");
            using (CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                connect.CancelAfter(ConnectTimeout);
                try
                {
                    await socket.ConnectAsync(servers[i], transport, connect.Token).ConfigureAwait(false);
                }
                catch (Exception error)
                    when (error is WebSocketException or HttpRequestException or OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (i + 1 < servers.Length)
                    {
                        continue;
                    }

                    if (error is OperationCanceledException)
                    {
                        throw new TimeoutException("连接弹幕服务超时。");
                    }

                    throw;
                }
            }

            // Once a ticket is sent, leave retry and ticket renewal to the room session.
            await ListenAsync(socket, connection, connected, receive, cancellationToken).ConfigureAwait(false);
            return;
        }
    }

    internal async Task ListenAsync(WebSocket socket, DanmakuConnection connection,
        Action connected, Action<LiveMessage> receive, CancellationToken cancellationToken)
    {
        using CancellationTokenSource session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        session.CancelAfter(ConnectTimeout);
        CancellationToken token = session.Token;
        DanmakuProtocol protocol = new();
        Task heartbeat = Task.CompletedTask;
        using PacketBuffer buffer = new();
        try
        {
            await socket.SendAsync(DanmakuProtocol.Join(connection), WebSocketMessageType.Binary,
                true, token).ConfigureAwait(false);

            while (true)
            {
                token.ThrowIfCancellationRequested();
                ReadOnlyMemory<byte> frame = await ReadFrameAsync(socket, buffer, token).ConfigureAwait(false);
                bool joined = protocol.Joined;
                bool replied = protocol.Read(frame, _messageClock.GetUtcNow());
                if (!joined && protocol.Joined)
                {
                    token.ThrowIfCancellationRequested();
                    session.CancelAfter(HeartbeatTimeout);
                    byte[] ping = DanmakuProtocol.Heartbeat();
                    await socket.SendAsync(ping, WebSocketMessageType.Binary, true, token).ConfigureAwait(false);
                    heartbeat = HeartbeatAsync(socket, ping, session);
                    connected();
                }
                else if (replied)
                {
                    session.CancelAfter(HeartbeatTimeout);
                }
                for (int i = 0; i < protocol.Messages.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    receive(protocol.Messages[i]);
                }

                // 下播后长连接可能仍然有效。先交付同一批次的全部事件，再把重连交给房间会话。
                if (protocol.StreamEnded)
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
            when (token.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(protocol.Joined ? "弹幕服务心跳超时。" : "等待直播间连接确认超时。");
        }
        finally
        {
            session.Cancel();
            try
            {
                await heartbeat.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The receiving loop owns the session lifetime.
            }
        }
    }

    private static async ValueTask<ReadOnlyMemory<byte>> ReadFrameAsync(
        WebSocket socket,
        PacketBuffer buffer,
        CancellationToken ct)
    {
        int length = 0;
        while (true)
        {
            if (length == DanmakuProtocol.MaxFrameSize)
            {
                throw new InvalidDataException("弹幕数据帧过大。");
            }

            Memory<byte> destination = buffer.Writable(length, DanmakuProtocol.MaxFrameSize);
            ValueWebSocketReceiveResult frame = await socket.ReceiveAsync(destination, ct).ConfigureAwait(false);
            if (frame.MessageType == WebSocketMessageType.Close)
            {
                throw new WebSocketException("弹幕服务已关闭连接。");
            }

            if (frame.MessageType != WebSocketMessageType.Binary)
            {
                throw new InvalidDataException("弹幕数据帧格式异常。");
            }

            length += frame.Count;
            if (frame.EndOfMessage)
            {
                return buffer.Written(length);
            }
        }
    }

    private static async Task HeartbeatAsync(WebSocket socket, byte[] ping, CancellationTokenSource session)
    {
        CancellationToken token = session.Token;
        try
        {
            while (true)
            {
                await Task.Delay(HeartbeatInterval, token).ConfigureAwait(false);
                await socket.SendAsync(ping, WebSocketMessageType.Binary, true, token).ConfigureAwait(false);
            }
        }
        finally
        {
            // A failed write must also unblock the reader.
            session.Cancel();
        }
    }
}
