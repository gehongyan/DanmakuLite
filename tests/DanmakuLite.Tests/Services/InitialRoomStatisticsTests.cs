using DanmakuLite.Services.Rooms;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class InitialRoomStatisticsTests
{
    private static readonly Room Room = new(123, 10, "主播", "直播", true, null);

    [Fact]
    public async Task SwitchingVisibleStatisticsOnlyRequestsNewMissingCountersOncePerConnection()
    {
        using var first = new CancellationTokenSource();
        using var next = new CancellationTokenSource();
        MessageTimeline timeline = new();
        InitialRoomStatistics initial = new(timeline);
        var requests = new List<LiveEventKind[]>();
        Task<IReadOnlyDictionary<LiveEventKind, string>> Fetch(long room, IReadOnlyCollection<LiveEventKind> missing,
            CancellationToken token)
        {
            Assert.Equal(123, room);
            requests.Add(missing.ToArray());
            return Task.FromResult<IReadOnlyDictionary<LiveEventKind, string>>(missing.ToDictionary(kind => kind, _ => "0"));
        }

        timeline.SetVisibleEvents([LiveEventKind.Online, LiveEventKind.HighEnergy, LiveEventKind.Rank]);
        await initial.SeedAsync(Room, first.Token, Fetch);
        Assert.Empty(requests);
        timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.Online]);
        await initial.SeedAsync(Room, first.Token, Fetch);
        Assert.Equal(LiveEventKind.LikeCount, Assert.Single(Assert.Single(requests)));
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "31", DateTimeOffset.Now)
            { Event = LiveEventKind.Watched });
        timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.Watched, LiveEventKind.Followers]);
        await initial.SeedAsync(Room, first.Token, Fetch);
        Assert.Equal(LiveEventKind.Followers, Assert.Single(requests[1]));
        Assert.Equal("31", timeline.ReadStatistics()[LiveEventKind.Watched]);
        timeline.SetVisibleEvents([]);
        await initial.SeedAsync(Room, first.Token, Fetch);
        timeline.SetVisibleEvents([LiveEventKind.LikeCount]);
        await initial.SeedAsync(Room, first.Token, Fetch);
        Assert.Equal(2, requests.Count);

        first.Cancel();
        timeline.ClearStatistics();
        await initial.SeedAsync(Room, first.Token, Fetch);
        Assert.Empty(timeline.ReadStatistics());
        await initial.SeedAsync(Room, next.Token, Fetch);
        Assert.Equal(3, requests.Count);
        Assert.Equal("0", timeline.ReadStatistics()[LiveEventKind.LikeCount]);
    }

    [Fact]
    public async Task InFlightSnapshotIsSharedAndCannotOverwriteSocketDataOrReenableHiddenItems()
    {
        using var source = new CancellationTokenSource();
        MessageTimeline timeline = new();
        InitialRoomStatistics initial = new(timeline);
        var pending = new TaskCompletionSource<IReadOnlyDictionary<LiveEventKind, string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task Seed() => initial.SeedAsync(Room, source.Token, (_, _, _) =>
        {
            calls++;
            return pending.Task;
        });
        timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.FanClub]);
        var loading = Seed();
        await Seed().WaitAsync(TimeSpan.FromSeconds(2));
        timeline.SetVisibleEvents([LiveEventKind.LikeCount]);
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "12", DateTimeOffset.Now)
            { Event = LiveEventKind.LikeCount });
        pending.SetResult(new Dictionary<LiveEventKind, string>
            { [LiveEventKind.LikeCount] = "5", [LiveEventKind.FanClub] = "0" });
        await loading;
        Assert.Equal("12", Assert.Single(timeline.ReadStatistics()).Value);
        timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.FanClub]);
        await Seed();
        Assert.Equal(1, calls);
        Assert.Equal("12", timeline.ReadStatistics()[LiveEventKind.LikeCount]);
        Assert.Equal("0", timeline.ReadStatistics()[LiveEventKind.FanClub]);
    }

    [Fact]
    public async Task FailedAndCancelledSnapshotsRemainIsolatedAcrossReconnects()
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        MessageTimeline timeline = new();
        InitialRoomStatistics initial = new(timeline);
        var pending = new TaskCompletionSource<IReadOnlyDictionary<LiveEventKind, string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        timeline.SetVisibleEvents([LiveEventKind.LikeCount]);
        var stale = initial.SeedAsync(Room, first.Token, (_, _, _) => pending.Task);
        first.Cancel();
        var calls = 0;
        Task Seed() => initial.SeedAsync(Room, second.Token, (_, _, _) =>
        {
            calls++;
            throw new BilibiliException(-352, "平台限制");
        });
        await Seed();
        pending.SetResult(new Dictionary<LiveEventKind, string> { [LiveEventKind.LikeCount] = "99" });
        await stale;
        await Seed();
        Assert.Equal(1, calls);
        Assert.Empty(timeline.ReadStatistics());
    }
}
