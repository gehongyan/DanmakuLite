using System.Net.WebSockets;
using DanmakuLite.Bilibili.Protocol;

namespace DanmakuLite.Bilibili.Tests.Protocol;

public sealed class DanmakuSocketTests
{
    private static readonly DanmakuConnection Connection = new(12, 34, null, "test-ticket", []);
    private static readonly byte[] Welcome = DanmakuProtocol.Packet(8, """{"code":0}"""u8);

    [Theory]
    [InlineData(443, true)]
    [InlineData(2245, true)]
    [InlineData(2244, false)]
    [InlineData(2246, false)]
    public void ChatServerAllowsOnlyKnownSecurePorts(int port, bool allowed)
    {
        var server = new Uri($"wss://test.chat.bilibili.com:{port}/sub");
        Assert.Equal(allowed, DanmakuConnection.IsChatServer(server));
    }

    [Fact]
    public async Task UntrustedEndpointsNeverReceiveTheTicket()
    {
        var connection = Connection with
        {
            Servers = [
                new("ws://test.chat.bilibili.com/sub"),
                new("wss://test.chat.bilibili.com.invalid/sub"),
                new("wss://test.chat.bilibili.com:8443/sub"),
                new("wss://user@test.chat.bilibili.com/sub"),
                new("wss://test.chat.bilibili.com/other"),
                new("wss://test.chat.bilibili.com/sub?q=1")
            ]
        };
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new DanmakuSocket().RunAsync(connection, () => Assert.Fail(), _ => Assert.Fail(), CancellationToken.None));
    }

    [Fact]
    public async Task ReassembledMessagesFollowWelcomeAndHeartbeatAndStopOnCancellation()
    {
        var chat = DanmakuProtocol.Packet(5, """{"cmd":"DANMU_MSG","info":[[],"早安"]}"""u8, 0);
        byte[] large = [.. DanmakuProtocol.Packet(19, new byte[32000]), .. chat, .. chat];
        using var socket = new ScriptedWebSocket(chat, Welcome, Welcome, large);
        using var stop = new CancellationTokenSource();
        var events = new List<string>();
        Action cancel = stop.Cancel;
        var task = new DanmakuSocket().ListenAsync(socket, Connection, () => events.Add("连接成功"), row =>
        {
            events.Add(row.Text);
            cancel();
        }, stop.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(task.IsCanceled);
        Assert.Equal(["连接成功", "早安"], events);
        Assert.Collection(socket.Sent,
            packet => Assert.Equal(DanmakuProtocol.Join(Connection), packet),
            packet => Assert.Equal("00000010001000010000000200000001", Convert.ToHexString(packet)));
    }

    [Fact]
    public async Task StreamEndDrainsMessagesOnBothSidesBeforeReturning()
    {
        var chat = DanmakuProtocol.Packet(5, """{"cmd":"DANMU_MSG","info":[[],"再见"]}"""u8, 0);
        var end = DanmakuProtocol.Packet(5, """{"cmd":"PREPARING","roomid":"12"}"""u8, 0);
        var gift = DanmakuProtocol.Packet(5, """{"cmd":"SEND_GIFT","data":{"num":1,"giftName":"花"}}"""u8, 0);
        byte[] batch = [.. chat, .. end, .. gift];
        using var socket = new ScriptedWebSocket(Welcome, batch, chat);
        MessageClock clock = new();
        DanmakuSocket listener = new(clock);
        List<string> seen = [];
        List<DateTimeOffset> timestamps = [];
        await listener.ListenAsync(socket, Connection, () => clock.Advance(TimeSpan.FromSeconds(3)), row =>
        {
            seen.Add(row.Text);
            timestamps.Add(row.SentAt);
            clock.Advance(TimeSpan.FromSeconds(1));
        }, CancellationToken.None);
        Assert.Equal(["再见", "主播下播了", "花"], seen);
        Assert.All(timestamps, timestamp => Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(3), timestamp));
    }

    [Fact]
    public async Task PeerClosureIsReportedAsNetworkFailure()
    {
        using var socket = new ScriptedWebSocket(Welcome);
        await Assert.ThrowsAsync<WebSocketException>(() =>
            new DanmakuSocket().ListenAsync(socket, Connection, () => { }, _ => Assert.Fail(), CancellationToken.None));
        Assert.Equal(2, socket.Sent.Count);
    }

    [Fact]
    public async Task BrokenFirstHeartbeatSurfacesTheWriteErrorWithoutAnnouncingReady()
    {
        using var socket = new ScriptedWebSocket(Welcome) { FailHeartbeat = true };
        var error = await Assert.ThrowsAsync<WebSocketException>(() =>
            new DanmakuSocket().ListenAsync(socket, Connection, () => Assert.Fail(), _ => Assert.Fail(), CancellationToken.None));
        Assert.Equal("心跳发送失败", error.Message);
    }

    [Fact]
    public async Task TooLargeFragmentedMessageIsRejectedBeforeDispatch()
    {
        using var socket = new ScriptedWebSocket(Welcome, new byte[DanmakuProtocol.MaxFrameSize + 1]);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new DanmakuSocket().ListenAsync(socket, Connection, () => { }, _ => Assert.Fail(), CancellationToken.None));
    }
}
