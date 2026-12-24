using System.Buffers;
using System.Net.WebSockets;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Protocol;

public sealed class DanmakuSocket
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(45);

    public async Task RunAsync(DanmakuConnection connection, Action connected, Action<LiveMessage> receive,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(connected);
        ArgumentNullException.ThrowIfNull(receive);
        cancellationToken.ThrowIfCancellationRequested();
        if (connection.RoomId <= 0 || connection.UserId < 0 || string.IsNullOrWhiteSpace(connection.Token))
            throw new InvalidDataException("直播间连接信息不完整。");

        var servers = connection.Servers.Where(DanmakuConnection.IsChatServer).Distinct().Take(3).ToArray();
        if (servers.Length == 0) throw new InvalidDataException("暂未取得可用的直播弹幕服务。");

        using var transport = new HttpMessageInvoker(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
        for (var i = 0; i < servers.Length; i++)
        {
            using var socket = new ClientWebSocket();
            socket.Options.SetRequestHeader("Origin", "https://live.bilibili.com");
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                connect.CancelAfter(ConnectTimeout);
                try
                {
                    await socket.ConnectAsync(servers[i], transport, connect.Token).ConfigureAwait(false);
                }
                catch (Exception error) when (error is WebSocketException or HttpRequestException or OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (i + 1 < servers.Length) continue;
                    if (error is OperationCanceledException) throw new TimeoutException("连接弹幕服务超时。");
                    throw;
                }
            }

            // Once a ticket is sent, leave retry and ticket renewal to the room session.
            await ListenAsync(socket, connection, connected, receive, cancellationToken).ConfigureAwait(false);
            return;
        }
    }

    internal static async Task ListenAsync(WebSocket socket, DanmakuConnection connection,
        Action connected, Action<LiveMessage> receive, CancellationToken cancellationToken)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        session.CancelAfter(ConnectTimeout);
        var token = session.Token;
        var protocol = new DanmakuProtocol();
        var heartbeat = Task.CompletedTask;
        var buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            await socket.SendAsync(DanmakuProtocol.Join(connection), WebSocketMessageType.Binary,
                true, token).ConfigureAwait(false);

            while (true)
            {
                token.ThrowIfCancellationRequested();
                var length = 0;
                ValueWebSocketReceiveResult frame;
                do
                {
                    if (length == DanmakuProtocol.MaxFrameSize)
                        throw new InvalidDataException("弹幕数据帧过大。");
                    if (length == buffer.Length)
                    {
                        var next = ArrayPool<byte>.Shared.Rent(length * 2);
                        buffer.AsSpan(0, length).CopyTo(next);
                        ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
                        buffer = next;
                    }
                    var segment = buffer.AsMemory(length, Math.Min(buffer.Length, DanmakuProtocol.MaxFrameSize) - length);
                    frame = await socket.ReceiveAsync(segment, token).ConfigureAwait(false);
                    if (frame.MessageType == WebSocketMessageType.Close)
                        throw new WebSocketException("弹幕服务已关闭连接。");
                    if (frame.MessageType != WebSocketMessageType.Binary)
                        throw new InvalidDataException("弹幕数据帧格式异常。");
                    length += frame.Count;
                }
                while (!frame.EndOfMessage);

                var joined = protocol.Joined;
                var replied = protocol.Read(buffer.AsMemory(0, length), DateTimeOffset.UtcNow);
                if (!joined && protocol.Joined)
                {
                    token.ThrowIfCancellationRequested();
                    session.CancelAfter(HeartbeatTimeout);
                    var ping = DanmakuProtocol.Heartbeat();
                    await socket.SendAsync(ping, WebSocketMessageType.Binary, true, token).ConfigureAwait(false);
                    heartbeat = HeartbeatAsync(socket, ping, session);
                    connected();
                }
                else if (replied)
                {
                    session.CancelAfter(HeartbeatTimeout);
                }
                foreach (var message in protocol.Messages)
                {
                    token.ThrowIfCancellationRequested();
                    receive(message);
                }
                // A room can stay connected after the stream ends. Drain this whole batch before rechecking it.
                if (protocol.StreamEnded) return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(protocol.Joined ? "弹幕服务心跳超时。" : "等待直播间连接确认超时。");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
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

    private static async Task HeartbeatAsync(WebSocket socket, byte[] ping, CancellationTokenSource session)
    {
        var token = session.Token;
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
