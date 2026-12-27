using System.Net.WebSockets;

namespace DanmakuLite.Bilibili.Tests.Protocol;

internal sealed class ScriptedWebSocket(params byte[][] incoming) : WebSocket
{
    private int _index;
    private int _offset;
    internal List<byte[]> Sent { get; } = [];
    internal bool FailHeartbeat { get; init; }

    public override WebSocketCloseStatus? CloseStatus => null;
    public override string? CloseStatusDescription => null;
    public override WebSocketState State => WebSocketState.Open;
    public override string? SubProtocol => null;

    public override Task<WebSocketReceiveResult> ReceiveAsync(
        ArraySegment<byte> buffer,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_index == incoming.Length)
        {
            return Task.FromResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true));
        }

        byte[] frame = incoming[_index];
        // Split inside the length header as well as at the caller's receive-buffer boundary.
        int count = Math.Min(frame.Length - _offset, _offset == 0 ? Math.Min(7, buffer.Count) : buffer.Count);
        frame.AsSpan(_offset, count).CopyTo(buffer.AsSpan());
        _offset += count;
        bool end = _offset == frame.Length;
        if (end)
        {
            _index++;
            _offset = 0;
        }
        return Task.FromResult(new WebSocketReceiveResult(count, WebSocketMessageType.Binary, end));
    }

    public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType,
        bool endOfMessage, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Sent.Count > 0 && FailHeartbeat)
        {
            throw new WebSocketException("心跳发送失败");
        }

        Sent.Add(buffer.ToArray());
        return Task.CompletedTask;
    }

    public override void Abort() { }
    public override void Dispose() { }
    public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription,
        CancellationToken cancellationToken) => Task.CompletedTask;
    public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription,
        CancellationToken cancellationToken) => Task.CompletedTask;
}
