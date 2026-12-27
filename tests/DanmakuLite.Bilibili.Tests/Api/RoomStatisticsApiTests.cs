using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class RoomStatisticsApiTests
{
    private const string PublicPage = """
        <html><script>window.__NEPTUNE_IS_MY_WAIFU__ = {
          "roomInfoRes":{"code":0,"data":{
            "room_info":{"room_id":123,"live_status":1,"online":9876},
            "room_rank_info":{"user_rank_entry":{"user_contribution_rank_entry":{"count":42}}},
            "like_info_v3":{"total_likes":0,"count_block":false},
            "watched_show":{"switch":true,"num":"56"},
            "anchor_info":{"relation_info":{"attention":12345},"medal_info":{"fansclub":8}}
          }}
        };</script><script src="/unused"></script></html>
        """;

    [Fact]
    public async Task ReadsVisibleStatisticsInOneAnonymousRequestAndPreservesRealZero()
    {
        var handler = new ApiHandler();
        handler.Queue((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://live.bilibili.com/123", request.RequestUri!.AbsoluteUri);
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.Equal("text/html", Assert.Single(request.Headers.Accept).MediaType);
            return Task.FromResult(ApiHandler.Reply(PublicPage, "SESSDATA=ignored"));
        });
        using var client = handler.SignedIn();
        var original = client.ExportSession();
        var values = await client.GetRoomStatisticsAsync(123,
            [LiveEventKind.LikeCount, LiveEventKind.Watched, LiveEventKind.Followers, LiveEventKind.FanClub,
                LiveEventKind.Online, LiveEventKind.HighEnergy, LiveEventKind.Rank], default);

        Assert.Equal(1, handler.RequestCount);
        Assert.Equal(original, client.ExportSession());
        Assert.Equal(4, values.Count);
        Assert.Equal("0", values[LiveEventKind.LikeCount]);
        Assert.Equal("56", values[LiveEventKind.Watched]);
        Assert.Equal("12345", values[LiveEventKind.Followers]);
        Assert.Equal("8", values[LiveEventKind.FanClub]);
    }

    [Fact]
    public async Task SkipsRequestsWithoutSupportedMissingStatistics()
    {
        var handler = new ApiHandler();
        using var client = new BilibiliClient(handler);
        Assert.Empty(await client.GetRoomStatisticsAsync(123, [], default));
        Assert.Empty(await client.GetRoomStatisticsAsync(123,
            [LiveEventKind.Online, LiveEventKind.HighEnergy, LiveEventKind.Rank], default));
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task RejectsOtherRoomsOfflineAndHiddenOrMalformedCounts()
    {
        var handler = new ApiHandler();
        handler.Queue(PublicPage);
        handler.Queue(PublicPage.Replace("\"live_status\":1", "\"live_status\":0"));
        handler.Queue("""
            <script>window.__NEPTUNE_IS_MY_WAIFU__={"roomInfoRes":{"code":0,"data":{
              "room_info":{"room_id":123,"live_status":1},
              "like_info_v3":{"count_block":true,"total_likes":11},
              "watched_show":{"switch":false,"num":22},
              "anchor_info":{"relation_info":{"attention":-1},"medal_info":null}
            }}}</script>
            """);
        using var client = new BilibiliClient(handler);
        LiveEventKind[] missing = [LiveEventKind.LikeCount, LiveEventKind.Watched,
            LiveEventKind.Followers, LiveEventKind.FanClub];

        Assert.Empty(await client.GetRoomStatisticsAsync(456, missing, default));
        Assert.Empty(await client.GetRoomStatisticsAsync(123, missing, default));
        Assert.Empty(await client.GetRoomStatisticsAsync(123, missing, default));
    }

    [Fact]
    public async Task ADelayedSnapshotCannotOverwriteNewerSocketEvents()
    {
        var timeline = new MessageTimeline();
        timeline.SetVisibleEvents([LiveEventKind.LikeCount, LiveEventKind.Watched]);
        var handler = new ApiHandler();
        handler.Queue((_, _) =>
        {
            timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "3", DateTimeOffset.Now)
                { Event = LiveEventKind.LikeCount });
            return Task.FromResult(ApiHandler.Reply(PublicPage));
        });
        using var client = new BilibiliClient(handler);
        var values = await client.GetRoomStatisticsAsync(123, timeline.MissingStatistics(), default);
        Assert.Equal(2, values.Count);
        timeline.SeedStatistics(values);
        var actual = timeline.ReadStatistics();
        Assert.Equal("3", actual[LiveEventKind.LikeCount]);
        Assert.Equal("56", actual[LiveEventKind.Watched]);
    }

    [Fact]
    public async Task CancellingRoomSelectionCancelsThePageRequest()
    {
        using var cts = new CancellationTokenSource();
        var handler = new ApiHandler();
        RequestGate gate = handler.PauseNext(PublicPage);
        using var client = new BilibiliClient(handler);
        Task selection = client.GetRoomStatisticsAsync(123, [LiveEventKind.LikeCount], cts.Token);
        CancellationToken requestToken = await gate.WaitForRequestAsync();
        await cts.CancelAsync();
        bool requestCanceled = requestToken.IsCancellationRequested;
        gate.Resume();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => selection);
        Assert.True(requestCanceled);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("<html>unavailable</html>")]
    [InlineData("<script>window.__NEPTUNE_IS_MY_WAIFU__={invalid}</script>")]
    public async Task MissingPageDataIsReportedWithoutRetries(string html)
    {
        var handler = new ApiHandler();
        handler.Queue(html);
        using var client = new BilibiliClient(handler);
        await Assert.ThrowsAsync<BilibiliException>(() =>
            client.GetRoomStatisticsAsync(123, [LiveEventKind.LikeCount], default));
        Assert.Equal(1, handler.RequestCount);
    }
}
