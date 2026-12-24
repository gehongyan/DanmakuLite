using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class RoomSessionTests
{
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
}
