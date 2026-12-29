using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class RoomRankApiTests
{
    private const string Navigation = """
        {"code":0,"data":{"mid":789,"isLogin":true,"wbi_img":{
          "img_url":"https://i0.hdslb.com/images/0123456789abcdef0123456789abcdef.png",
          "sub_url":"https://i0.hdslb.com/images/123456789abcdef0123456789abcdef0.png"
        }}}
        """;

    private const string Audience = """
        {"code":0,"data":{"count":91,"item":[
          {"rank":3,"uid":103,"name":"未公开","score":"0","uinfo":{"base":{"is_mystery":true}}},
          {"rank":"1","uid":101,"name":"星光","score":15,"guard_level":2},
          {"rank":2,"uid":102,"name":"雨点","score":0},
          {"rank":4,"uid":101,"name":"重复记录","score":4},
          {"rank":5,"uid":105,"name":"无效\n昵称","score":2},
          {"rank":6,"uid":106,"name":"隐藏","score":-1},
          {"rank":6,"uid":106,"name":"隐藏","is_mystery":1,"score":-1}
        ]}}
        """;

    private const string Guard = """
        {"code":0,"data":{"info":{"num":71,"page":4,"now":1},
          "top3":[
            {"rank":1,"score":12,"accompany":75,"uinfo":{"uid":11,"base":{"name":"流星"},"guard":{"level":1}}},
            {"rank":2,"score":7,"accompany":43,"uinfo":{"uid":12,"base":{"name":"白云"},"guard":{"level":2}}},
            {"rank":3,"score":0,"accompany":10,"uinfo":{"uid":13,"base":{"name":"山风"},"guard":{"level":3}}}
          ],
          "list":[
            {"rank":4,"score":0,"accompany":9,"uinfo":{"uid":14,"base":{"name":"花海"},"guard":{"level":3}}},
            {"rank":5,"uinfo":{"uid":11,"base":{"name":"重复榜首"}}},
            {"rank":6,"uinfo":{"uid":16,"base":{"name":"匿名昵称"},"anon":{}}}
          ],
          "extop":[{"rank":1,"uinfo":{"uid":11,"base":{"name":"重复展示位"}}}]
        }}
        """;

    [Fact]
    public async Task AudienceRankUsesTheMatchingPublicProfileForShortNames()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue("""
            {"code":0,"data":{"count":3,"item":[
              {"rank":1,"uid":11,"name":"晚风...","uinfo":{"uid":11,"base":{"name":"晚风拂过湖面"}}},
              {"rank":2,"uid":12,"name":"晚风...","uinfo":{"uid":11,"base":{"name":"晚风拂过湖面"}}},
              {"rank":3,"uid":13,"name":"晴天...","anon":{},"uinfo":{"uid":13,"base":{"name":"晴天与白云"}}}
            ]}}
            """);
        using BilibiliClient client = handler.SignedIn();
        RoomRankPage page = await client.GetRoomRankAsync(101, 202, RoomRankKind.Audience, 1, default);
        Assert.Equal(["晚风拂过湖面", "晚风...", "神秘人"], page.Items.Select(row => row.Name));
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task AudienceShowsZeroesMasksAnonymousRowsAndKeepsCountIndependentOfThePublicList()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue(Audience);
        handler.Queue(Audience);
        using BilibiliClient client = handler.SignedIn();

        RoomRankPage result = await client.GetRoomRankAsync(101, 202, RoomRankKind.Audience, 1, default);
        Assert.Equal(91, result.Total);
        Assert.False(result.HasMore);
        Assert.Equal([1, 2, 3, 6], result.Items.Select(row => row.Rank));
        Assert.Equal(["星光", "雨点", "神秘人", "神秘人"], result.Items.Select(row => row.Name));
        Assert.Equal([15L, 0L, 0L, null], result.Items.Select(row => row.Score));
        Assert.Equal([101L, 102L, 0L, 0L], result.Items.Select(row => row.UserId));
        Assert.Equal(2, result.Items[0].GuardLevel);
        Assert.Null(result.Items[0].AccompanyDays);

        await client.GetRoomRankAsync(101, 202, RoomRankKind.Audience, 1, default);
        Assert.Equal(3, handler.RequestCount);
        var request = handler.Requests[1];
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://live.bilibili.com/101", request.Referrer?.AbsoluteUri);
        Assert.Equal("/xlive/general-interface/v1/rank/queryContributionRank", request.Uri.AbsolutePath);
        Assert.Contains("room_id=101", request.Uri.Query);
        Assert.Contains("ruid=202", request.Uri.Query);
        Assert.Contains("type=online_rank", request.Uri.Query);
        Assert.Contains("switch=contribution_rank", request.Uri.Query);
        Assert.Contains("page_size=100", request.Uri.Query);
        Assert.Contains("web_location=444.8", request.Uri.Query);
        Assert.Contains("w_rid=", request.Uri.Query);
    }

    [Theory]
    [InlineData(RoomRankKind.GuardWeekly, 4)]
    [InlineData(RoomRankKind.GuardMonthly, 3)]
    [InlineData(RoomRankKind.GuardAccompany, 5)]
    public async Task MembersUseTheSelectedTabAndOnlyIncludeTopThreeOnce(RoomRankKind kind, int type)
    {
        ApiHandler handler = new();
        handler.Queue(Guard);
        handler.Queue("""
            {"code":0,"data":{"info":{"num":71,"page":4,"now":2},
              "top3":[{"rank":1,"uinfo":{"uid":11,"base":{"name":"重复榜首"}}}],
              "list":[{"rank":24,"uinfo":{"uid":24,"base":{"name":"晚霞"},"guard":{"level":3}}}]
            }}
            """);
        using BilibiliClient client = handler.SignedIn();
        RoomRankPage first = await client.GetRoomRankAsync(101, 202, kind, 1, default);
        Assert.Equal(71, first.Total);
        Assert.True(first.HasMore);
        Assert.Equal([1, 2, 3, 4, 6], first.Items.Select(row => row.Rank));
        Assert.Equal([1, 2, 3, 3, 0], first.Items.Select(row => row.GuardLevel));
        Assert.Equal("神秘人", first.Items[^1].Name);
        Assert.Equal(0, first.Items[^1].UserId);
        Assert.Equal(kind == RoomRankKind.GuardAccompany ? 75L : (long?)null, first.Items[0].AccompanyDays);
        Assert.Equal(12, first.Items[0].Score);
        RoomRankPage second = await client.GetRoomRankAsync(101, 202, kind, 2, default);
        Assert.Equal(24, Assert.Single(second.Items).Rank);
        Assert.Equal(2, handler.RequestCount);
        Uri uri = handler.Requests[1].Uri;
        Assert.Equal("/xlive/app-room/v2/guardTab/topListNew", uri.AbsolutePath);
        Assert.Equal($"?roomid=101&page=2&ruid=202&page_size=20&typ={type}&platform=web", uri.Query);
    }

    [Fact]
    public async Task EmptyOrLastMemberPageStopsLoading()
    {
        ApiHandler handler = new();
        handler.Queue("""{"code":0,"data":{"info":{"num":0,"page":0,"now":0},"list":null}}""");
        handler.Queue("""
            {"code":0,"data":{"info":{"num":24,"page":2,"now":2},
              "list":[{"rank":24,"uinfo":{"base":{"name":"观众"}}}]}}
            """);
        using BilibiliClient client = new(handler);
        RoomRankPage empty = await client.GetRoomRankAsync(101, 202, RoomRankKind.GuardWeekly, 1, default);
        Assert.Empty(empty.Items);
        Assert.False(empty.HasMore);
        RoomRankPage last = await client.GetRoomRankAsync(101, 202, RoomRankKind.GuardWeekly, 2, default);
        Assert.Single(last.Items);
        Assert.False(last.HasMore);
    }

    [Fact]
    public async Task InvalidArgumentsAndCancellationNeverStartNetworkWork()
    {
        ApiHandler handler = new();
        using BilibiliClient client = new(handler);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.GetRoomRankAsync(101, 202, RoomRankKind.Audience, 2, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.GetRoomRankAsync(101, 0, RoomRankKind.GuardMonthly, 1, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.GetRoomRankAsync(101, 202, (RoomRankKind)51, 1, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetRoomRankAsync(101, 202, RoomRankKind.GuardMonthly, 1, new CancellationToken(true)));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ChangedSessionsDiscardLateResponsesAndInvalidPagesAreNotAccepted()
    {
        ApiHandler handler = new();
        RequestGate gate = handler.PauseNext(Guard);
        handler.Queue(Guard);
        using BilibiliClient client = handler.SignedIn();
        Task<RoomRankPage> pending = client.GetRoomRankAsync(101, 202, RoomRankKind.GuardWeekly, 1, default);
        await gate.WaitForRequestAsync();
        client.ClearSession();
        gate.Resume();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() => pending);
        Assert.Equal(-101, error.Code);
        await Assert.ThrowsAsync<BilibiliException>(() =>
            client.GetRoomRankAsync(101, 202, RoomRankKind.GuardWeekly, 2, default));
    }
}
