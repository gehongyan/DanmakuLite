using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class RoomApiTests
{
    private const string RoomReply = """
        {"code":0,"data":{"room_id":123456,"short_id":12,"uid":789,"title":"夜聊","live_status":1}}
        """;

    [Theory]
    [InlineData(12)]
    [InlineData(123456)]
    public async Task RoomResolutionCanonicalizesBothNumberFormatsAndVerifiesTheOwner(long id)
    {
        var handler = new ApiHandler();
        handler.Queue(RoomReply);
        handler.Queue((req, _) =>
        {
            Assert.Equal("/live_user/v1/Master/info?uid=789", req.RequestUri!.PathAndQuery);
            return Task.FromResult(ApiHandler.Reply("""
                {"code":0,"data":{"info":{"uid":789,"uname":"小松","face":"https://other.test/not-an-avatar"}}}
                """));
        });
        using var client = new BilibiliClient(handler);
        var room = await client.GetRoomAsync(id, default);
        Assert.Equal(new Room(123456, 789, "小松", "夜聊", true, null), room);
    }

    [Fact]
    public async Task RoomResolutionRejectsUnrelatedIdAndOwner()
    {
        var handler = new ApiHandler();
        handler.Queue(RoomReply);
        handler.Queue(RoomReply);
        handler.Queue("""{"code":0,"data":{"info":{"uid":444,"uname":"他人"}}}""");
        using var client = new BilibiliClient(handler);
        await Assert.ThrowsAsync<BilibiliException>(() => client.GetRoomAsync(55, default));
        await Assert.ThrowsAsync<BilibiliException>(() => client.GetRoomAsync(12, default));
    }

    [Theory]
    [InlineData("  虚拟歌手 ", "虚拟歌手")]
    [InlineData("", "虚拟主播")]
    [InlineData("  ", "虚拟主播")]
    public async Task InitialRoomMetadataUsesTheSpecificAreaWithAParentFallback(string area, string expected)
    {
        var handler = new ApiHandler();
        handler.Queue($$$"""
            {"code":0,"data":{"room_id":101,"uid":7,"title":"  今晚听歌  ","live_status":0,
              "area_name":"{{{area}}}","parent_area_name":"虚拟主播"}}
            """);
        handler.Queue("""{"code":0,"data":{"info":{"uid":7,"uname":"模拟主播"}}}""");
        using var client = new BilibiliClient(handler);
        var room = await client.GetRoomAsync(101, default);
        Assert.Equal("今晚听歌", room.Title);
        Assert.Equal(expected, room.Area);
        Assert.False(room.IsLive);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task OnlineFollowingsSkipReplaysDuplicatesAndInvalidRoomNumbers()
    {
        var handler = new ApiHandler();
        handler.Queue("""
            {"code":0,"data":{"rooms":[],"list":[
              {"uid":8,"uname":"直播","room_id":501,"live_status":1},
              {"uid":8,"uname":"重复","room_id":501,"live_status":1},
              {"uid":9,"uname":"轮播","room_id":502,"live_status":2},
              {"uid":10,"uname":"无效","roomid":0,"live_status":1}
            ]}}
            """);
        using var client = handler.SignedIn();
        var live = await client.GetLiveFollowingsAsync(default);
        Assert.Equal(new Room(501, 8, "直播", "", true, null), Assert.Single(live));
    }

    [Theory]
    [InlineData("totalPage", 3, true)]
    [InlineData("totalPage", 2, false)]
    [InlineData("totalCount", 21, true)]
    [InlineData("total", 20, false)]
    public async Task FollowingPageRequestsOnlyTheSpecifiedPage(string field, int value, bool hasMore)
    {
        var handler = new ApiHandler();
        handler.Queue((req, _) =>
        {
            Assert.Equal("/xlive/web-ucenter/user/following?page=2&page_size=10&ignoreRecord=1&hit_ab=true",
                req.RequestUri!.PathAndQuery);
            return Task.FromResult(ApiHandler.Reply($$$"""
                {"code":0,"data":{"{{{field}}}":{{{value}}},"list":[{"uid":8,"roomid":99,"nickname":"星海"}]}}
                """));
        });
        using var client = handler.SignedIn();
        var page = await client.GetFollowingPageAsync(2, default);
        Assert.Equal(new Room(99, 8, "星海", "", false, null), Assert.Single(page.Items));
        Assert.Equal(hasMore, page.HasMore);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData("\"10\"", 10)]
    [InlineData("0", 0)]
    [InlineData("null", null)]
    [InlineData("-1", null)]
    [InlineData("2147483648", null)]
    public async Task FollowingPagesReadLiveTotalIndependentlyOfTheFollowingCount(string value, int? expected)
    {
        var handler = new ApiHandler();
        handler.Queue($$$"""
            {"code":0,"data":{"totalPage":8,"count":76,"live_count":{{{value}}},
                "list":[{"uid":8,"roomid":99,"live_status":0}]}}
            """);
        using var client = handler.SignedIn();
        var page = await client.GetFollowingPageAsync(1, default);
        Assert.Equal(expected, page.LiveCount);
        Assert.True(page.HasMore);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(9, false)]
    public async Task FollowingPageUsesRawPageLengthBeforeDeduplicationWhenTotalsAreMissing(int count, bool hasMore)
    {
        var handler = new ApiHandler();
        var rows = string.Join(",", Enumerable.Repeat("""{"uid":8,"roomid":99}""", count));
        handler.Queue($$$"""{"code":0,"data":{"list":[{{{rows}}}]}}""");
        using var client = handler.SignedIn();
        var page = await client.GetFollowingPageAsync(1, default);
        Assert.Single(page.Items);
        Assert.Null(page.LiveCount);
        Assert.Equal(hasMore, page.HasMore);
    }

    [Fact]
    public async Task FollowingPageRejectsInvalidPageAndGuestBeforeRequesting()
    {
        var handler = new ApiHandler();
        using var client = handler.SignedIn();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetFollowingPageAsync(0, default));
        client.ClearSession();
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.GetFollowingPageAsync(1, default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task FollowsIncludeOfflineRoomsAndIgnoreOverlappingEntriesAcrossPages()
    {
        var handler = new ApiHandler();
        handler.Queue("""
            {"code":0,"data":{"totalPage":2,"list":[{"uid":8,"roomid":99,"nickname":"星海","live_status":0}]}}
            """);
        handler.Queue((req, _) =>
        {
            Assert.Contains("page=2&", req.RequestUri!.Query);
            return Task.FromResult(ApiHandler.Reply("""
                {"code":0,"data":{"totalPage":2,"list":[
                  {"uid":8,"roomid":99,"nickname":"星海","live_status":0},
                  {"uid":9,"roomid":"101","uname":"兔子","live_status":1}
                ]}}
                """));
        });
        using var client = handler.SignedIn();
        List<Room> rooms = [];
        await foreach (var page in client.GetFollowingsAsync(default)) rooms.AddRange(page);
        Assert.Equal([new Room(99, 8, "星海", "", false, null), new Room(101, 9, "兔子", "", true, null)], rooms);
    }
}
