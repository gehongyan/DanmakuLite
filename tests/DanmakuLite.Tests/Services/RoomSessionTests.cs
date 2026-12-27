using DanmakuLite.Services.Rooms;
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
        List<RoomConnectionStatus> states = [];

        Task waiting = current.RunAsync(states.Add, cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(RoomConnectionState.Offline, Assert.Single(states).State);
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
}
