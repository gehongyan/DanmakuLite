using System.IO;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Services;

[Collection(nameof(WpfCollection))]
public sealed class RoomConnectionTests(WpfTestHost host)
{
    private static readonly Room Live = new(101, 7, "模拟主播", "直播中", true, null);

    private static Func<TimeSpan, CancellationToken, Task> RecordDelays(
        List<TimeSpan> delays,
        int limit,
        Action stop) => (duration, _) =>
    {
        delays.Add(duration);
        if (delays.Count == limit)
        {
            stop();
        }

        return Task.CompletedTask;
    };

    [Fact]
    public async Task RepeatedFailuresBackOffUntilTheNextHandshake()
    {
        using CancellationTokenSource stop = new();
        TestRoomStream stream = new(Live)
        {
            Listen = (attempt, joined, _, _) =>
            {
                if (attempt == 8)
                {
                    joined();
                }

                return Task.FromException(new IOException("模拟断线"));
            }
        };
        List<TimeSpan> delays = [];
        RoomSession session = new(stream, Live, RecordDelays(delays, 9, stop.Cancel));

        await session.RunAsync(_ => { }, stop.Token);

        Assert.Equal([3, 6, 12, 24, 48, 90, 90, 3, 6], delays.Select(delay => (int)delay.TotalSeconds));
        Assert.Equal(9, stream.ListenCount);
        Assert.Equal(8, stream.RefreshCount);
        Assert.False(session.IsConnected);
    }

    [Fact]
    public async Task OfflineRoomsWaitAMinuteBeforeRefreshingAndOnlyListenAfterGoingLive()
    {
        using CancellationTokenSource stop = new();
        TestRoomStream stream = new(Live);
        List<TimeSpan> delays = [];
        RoomSession session = new(stream, Live with { IsLive = false }, RecordDelays(delays, 2, stop.Cancel));

        await session.RunAsync(_ => { }, stop.Token);

        Assert.Equal([TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(3)], delays);
        Assert.Equal(1, stream.RefreshCount);
        Assert.Equal(1, stream.ListenCount);
        Assert.Equal(0, stream.SnapshotCount);
        Assert.Equal(LiveEventKind.LiveStart, Assert.Single(session.Timeline.Read()).Message.Event);
        Assert.False(session.Room.IsLive);
    }

    [Theory]
    [InlineData(101, 8)]
    [InlineData(102, 7)]
    public async Task AutomaticRefreshCannotCrossRoomOrBroadcasterBoundaries(long roomId, long userId)
    {
        TestRoomStream stream = new(Live with { RoomId = roomId, UserId = userId });
        RoomSession session = new(stream, Live with { IsLive = false }, (_, _) => Task.CompletedTask);
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            session.RunAsync(_ => { }, CancellationToken.None));

        Assert.Contains("重新选择直播间", error.Message);
        Assert.Equal(0, stream.ListenCount);
        Assert.Equal(1, stream.RefreshCount);
        Assert.False(session.Room.IsLive);
        Assert.Empty(session.Timeline.Read());
    }

    [Fact]
    public async Task PlatformRejectionsGoToTheWindowWithoutRetrying()
    {
        TestRoomStream stream = new(Live)
        {
            Listen = (_, _, _, _) => Task.FromException(new BilibiliException(-352, "访问受限"))
        };
        RoomSession session = new(stream, Live, (_, _) => throw new InvalidOperationException("不应重试"));

        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            session.RunAsync(_ => { }, CancellationToken.None));

        Assert.Equal(-352, error.Code);
        Assert.Equal(1, stream.ListenCount);
        Assert.Equal(0, stream.RefreshCount);
    }

    [Fact]
    public async Task JoinedConnectionSharesItsSnapshotAndIgnoresMessagesAfterCancellation()
    {
        using CancellationTokenSource stop = new();
        Action<LiveMessage>? send = null;
        TestRoomStream stream = new(Live)
        {
            Listen = (_, connected, receive, token) =>
            {
                send = receive;
                connected();
                connected();
                return Task.Delay(Timeout.Infinite, token);
            }
        };
        RoomSession session = new(stream, Live, Task.Delay);
        session.Timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.Chat]);
        List<RoomConnectionState> states = [];
        List<Room> changes = [];
        Task? listening = null;
        await host.RunAsync(() =>
        {
            listening = session.RunAsync(status => states.Add(status.State), stop.Token, changes.Add);
        });
        Assert.NotNull(listening);
        Assert.NotNull(send);

        await host.RunAsync(() =>
        {
            Assert.True(session.IsConnected);
            session.SeedMissingStatistics();
            Assert.Equal(1, stream.SnapshotCount);
            send(new LiveMessage(MessageKind.Interaction, "", "", DateTimeOffset.UnixEpoch)
            {
                Event = LiveEventKind.RoomChange,
                RoomTitle = "新标题"
            });
        });
        await host.RunAsync(() =>
        {
            Assert.Equal("新标题", Assert.Single(changes).Title);
            stop.Cancel();
            send(new LiveMessage(MessageKind.Chat, "观众", "过期消息", DateTimeOffset.UnixEpoch));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listening.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Empty(session.Timeline.Read());
        Assert.Equal([RoomConnectionState.Connecting, RoomConnectionState.Connected], states);
        Assert.False(session.IsConnected);
    }
}
