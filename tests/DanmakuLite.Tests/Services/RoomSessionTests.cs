using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class RoomSessionTests
{
    [Fact]
    public void PartialRoomChangesUpdateTheHeaderEvenWithAllEventsHiddenWithoutAddingMessages()
    {
        using var client = new BilibiliClient();
        var original = new Room(101, 7, "模拟主播", "欢迎来到直播间", true, null) { Area = "聊天" };
        var session = new RoomSession(client, original);
        session.Timeline.SetVisibleEvents([]);
        var revision = session.Timeline.Revision;
        var change = new LiveMessage(MessageKind.Interaction, "", "不从文案解析", DateTimeOffset.Now)
            { Event = LiveEventKind.RoomChange, RoomTitle = "  春日歌单  " };
        session.Receive(change);
        Assert.Equal(original with { Title = "春日歌单" }, session.Room);
        session.Receive(change with { RoomTitle = " ", RoomArea = "  音乐  " });
        Assert.Equal(original with { Title = "春日歌单", Area = "音乐" }, session.Room);
        var latest = session.Room;
        session.Receive(change with { RoomTitle = null, RoomArea = null });
        session.Receive(change with { RoomArea = "音乐" });
        Assert.Same(latest, session.Room);
        Assert.Equal(revision, session.Timeline.Revision);
        session.Timeline.SetVisibleEvents(Enum.GetValues<LiveEventKind>());
        session.Receive(change with { RoomTitle = "新标题", RoomArea = "新分区" });
        Assert.Equal(original with { Title = "新标题", Area = "新分区" }, session.Room);
        Assert.Empty(session.Timeline.Read());
    }

    [Fact]
    public void GuardChatsRemainSeparateFromTheEntranceSignalAndFromRegularChats()
    {
        using var client = new BilibiliClient();
        var session = new RoomSession(client, new Room(101, 7, "模拟主播", "春日歌单", true, null));
        List<LiveMessage> entrances = [];
        session.EntranceReceived += entrances.Add;
        session.Timeline.SetVisibleEvents([LiveEventKind.GuardChat]);
        var guardChat = new LiveMessage(MessageKind.Chat, "小夏", "晚上好", DateTimeOffset.Now, UserId: 77)
            { Event = LiveEventKind.GuardChat };
        session.Receive(guardChat);
        session.Receive(guardChat with { Event = null, Text = "普通弹幕" });
        session.Receive(guardChat with { Event = LiveEventKind.Mirror, Text = "跨房弹幕" });
        Assert.Empty(entrances);
        session.Receive(guardChat with { Kind = MessageKind.Interaction, Event = LiveEventKind.GuardEntry });
        Assert.Equal(LiveEventKind.GuardEntry, Assert.Single(entrances).Event);
        Assert.Equal(guardChat, Assert.Single(session.Timeline.Read()).Message);
    }

    [Fact]
    public async Task SameRoomRefreshUsesLatestStatusAndCancellationStopsOfflineWaiting()
    {
        using var client = new BilibiliClient();
        using var cancellation = new CancellationTokenSource();
        var first = new Room(123, 10, "主播", "直播", true, null);
        var previous = new RoomSession(client, first);
        previous.Timeline.Accept(new LiveMessage(MessageKind.Chat, "观众", "你好", DateTimeOffset.Now));
        var current = new RoomSession(client, first with { IsLive = false }, previous.Timeline);
        var states = new List<string>();

        var waiting = current.RunAsync((status, _, _) => states.Add(status), cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal("未开播", Assert.Single(states));
        Assert.Equal("你好", Assert.Single(current.Timeline.Read()).Message.Text);
    }

    [Theory]
    [InlineData(-101, true)]
    [InlineData(-111, true)]
    [InlineData(401, true)]
    [InlineData(-352, false)]
    [InlineData(429, false)]
    public void OnlyExpiredCredentialsTriggerSignIn(int code, bool expected) =>
        Assert.Equal(expected, Feedback.NeedsLogin(new BilibiliException(code, "平台提示")));

    [Fact]
    public async Task SwitchingVisibleStatisticsOnlyRequestsNewMissingCountersOncePerConnection()
    {
        using var client = new BilibiliClient();
        using var first = new CancellationTokenSource();
        using var next = new CancellationTokenSource();
        var session = new RoomSession(client, new Room(123, 10, "主播", "直播", true, null));
        var requests = new List<LiveEventKind[]>();
        Task<IReadOnlyDictionary<LiveEventKind, string>> Fetch(long room, IReadOnlyCollection<LiveEventKind> missing,
            CancellationToken token)
        {
            Assert.Equal(123, room);
            requests.Add(missing.ToArray());
            return Task.FromResult<IReadOnlyDictionary<LiveEventKind, string>>(missing.ToDictionary(kind => kind, _ => "0"));
        }

        session.Timeline.SetVisibleEvents([LiveEventKind.Online, LiveEventKind.HighEnergy, LiveEventKind.Rank]);
        await session.SeedStatisticsAsync(first.Token, Fetch);
        Assert.Empty(requests);
        session.Timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.Online]);
        await session.SeedStatisticsAsync(first.Token, Fetch);
        Assert.Equal(LiveEventKind.LikeCount, Assert.Single(Assert.Single(requests)));
        session.Timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "31", DateTimeOffset.Now)
            { Event = LiveEventKind.Watched });
        session.Timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.Watched, LiveEventKind.Followers]);
        await session.SeedStatisticsAsync(first.Token, Fetch);
        Assert.Equal(LiveEventKind.Followers, Assert.Single(requests[1]));
        Assert.Equal("31", session.Timeline.ReadStatistics()[LiveEventKind.Watched]);
        session.Timeline.SetVisibleEvents([]);
        await session.SeedStatisticsAsync(first.Token, Fetch);
        session.Timeline.SetVisibleEvents([LiveEventKind.LikeCount]);
        await session.SeedStatisticsAsync(first.Token, Fetch);
        Assert.Equal(2, requests.Count);

        first.Cancel();
        session.Timeline.ClearStatistics();
        await session.SeedStatisticsAsync(first.Token, Fetch);
        Assert.Empty(session.Timeline.ReadStatistics());
        await session.SeedStatisticsAsync(next.Token, Fetch);
        Assert.Equal(3, requests.Count);
        Assert.Equal("0", session.Timeline.ReadStatistics()[LiveEventKind.LikeCount]);
    }

    [Fact]
    public async Task InFlightSnapshotIsSharedAndCannotOverwriteSocketDataOrReenableHiddenItems()
    {
        using var client = new BilibiliClient();
        using var source = new CancellationTokenSource();
        var session = new RoomSession(client, new Room(123, 10, "主播", "直播", true, null));
        var pending = new TaskCompletionSource<IReadOnlyDictionary<LiveEventKind, string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task Seed() => session.SeedStatisticsAsync(source.Token, (_, _, _) =>
        {
            calls++;
            return pending.Task;
        });
        session.Timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.FanClub]);
        var loading = Seed();
        await Seed().WaitAsync(TimeSpan.FromSeconds(2));
        session.Timeline.SetVisibleEvents([LiveEventKind.LikeCount]);
        session.Timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "12", DateTimeOffset.Now)
            { Event = LiveEventKind.LikeCount });
        pending.SetResult(new Dictionary<LiveEventKind, string>
            { [LiveEventKind.LikeCount] = "5", [LiveEventKind.FanClub] = "0" });
        await loading;
        Assert.Equal("12", Assert.Single(session.Timeline.ReadStatistics()).Value);
        session.Timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.FanClub]);
        await Seed();
        Assert.Equal(1, calls);
        Assert.Equal("12", session.Timeline.ReadStatistics()[LiveEventKind.LikeCount]);
        Assert.Equal("0", session.Timeline.ReadStatistics()[LiveEventKind.FanClub]);
    }

    [Fact]
    public async Task FailedAndCancelledSnapshotsRemainIsolatedAcrossReconnects()
    {
        using var client = new BilibiliClient();
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var session = new RoomSession(client, new Room(123, 10, "主播", "直播", true, null));
        var pending = new TaskCompletionSource<IReadOnlyDictionary<LiveEventKind, string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        session.Timeline.SetVisibleEvents([LiveEventKind.LikeCount]);
        var stale = session.SeedStatisticsAsync(first.Token, (_, _, _) => pending.Task);
        first.Cancel();
        var calls = 0;
        Task Seed() => session.SeedStatisticsAsync(second.Token, (_, _, _) =>
        {
            calls++;
            throw new BilibiliException(-352, "平台限制");
        });
        await Seed();
        pending.SetResult(new Dictionary<LiveEventKind, string> { [LiveEventKind.LikeCount] = "99" });
        await stale;
        await Seed();
        Assert.Equal(1, calls);
        Assert.Empty(session.Timeline.ReadStatistics());
    }
}
