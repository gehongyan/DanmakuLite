using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class RoomSearchApiTests
{
    private const string Navigation = """
        {"code":0,"data":{"mid":789,"isLogin":true,"wbi_img":{
          "img_url":"https://i0.hdslb.com/images/0123456789abcdef0123456789abcdef.png",
          "sub_url":"https://i0.hdslb.com/images/123456789abcdef0123456789abcdef0.png"
        }}}
        """;

    [Fact]
    public async Task SignedSearchMergesBothGroupsAndKeepsOfflineAnchors()
    {
        var handler = new ApiHandler();
        handler.Queue(Navigation);
        handler.Queue((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://search.bilibili.com/", request.Headers.Referrer!.AbsoluteUri);
            Assert.Equal("api.bilibili.com", request.RequestUri!.Host);
            Assert.Equal("/x/web-interface/wbi/search/type", request.RequestUri.AbsolutePath);
            Assert.Matches(@"^\?keyword=%E6%98%9F%20%26%20A&page=1&search_type=live&wts=\d+&w_rid=[0-9a-f]{32}$",
                request.RequestUri.Query);
            Assert.Contains("SESSDATA=test-session", request.Headers.GetValues("Cookie").Single());
            return Task.FromResult(ApiHandler.Reply("""
                {"code":0,"data":{
                  "numPages":1,"pageinfo":{"live_room":{"numPages":1},"live_user":{"pages":"2"}},
                  "result":{"live_room":[
                    {"roomid":56,"uid":8,"uname":"小星","title":"<em class=\"keyword\">星</em> &amp; A",
                     "uface":"//i1.hdslb.com/a.jpg","live_status":1},
                    {"roomid":0,"uid":8},{"roomid":82,"uid":0}
                  ],"live_user":[
                    {"roomid":56,"uid":8,"uname":"重复"},
                    {"roomid":"84","uid":"9","uname":"<em class='keyword'>星</em>&lt;海&gt;",
                     "live_status":0,"uface":"https://other.test/b.jpg"}
                  ]}
                }}
                """));
        });
        handler.Queue((request, _) =>
        {
            Assert.Contains("&page=2&", request.RequestUri!.Query);
            return Task.FromResult(ApiHandler.Reply("""
                {"code":0,"data":{"pageinfo":{"live_user":{"numPages":2}},
                  "result":{"live_room":null,"live_user":[{"room_id":89,"uid":10,"uname":"小星","is_live":true}]}}}
                """));
        });
        using var client = handler.SignedIn();

        var first = await client.SearchRoomsAsync("  星 & A  ", 1, default);
        Assert.True(first.HasMore);
        Assert.Equal([
            new Room(56, 8, "小星", "星 & A", true, "https://i1.hdslb.com/a.jpg"),
            new Room(84, 9, "星<海>", "", false, null)
        ], first.Items);
        Assert.Equal(2, handler.RequestCount);

        var next = await client.SearchRoomsAsync("星 & A", 2, default);
        Assert.False(next.HasMore);
        Assert.True(Assert.Single(next.Items).IsLive);
        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task GuestUsesDeviceCookieAndReusesItForLaterKeywords()
    {
        var handler = new ApiHandler();
        handler.Queue(Navigation.Replace(@"""code"":0", @"""code"":-101").Replace("true", "false"));
        handler.Queue((request, _) =>
        {
            Assert.Equal("/x/frontend/finger/spi", request.RequestUri!.AbsolutePath);
            return Task.FromResult(ApiHandler.Reply("""{"code":0,"data":{"b_3":"guest-device"}}"""));
        });
        for (var i = 0; i < 2; i++)
            handler.Queue((request, _) =>
            {
                Assert.Equal("buvid3=guest-device", request.Headers.GetValues("Cookie").Single());
                return Task.FromResult(ApiHandler.Reply("""{"code":0,"data":{"result":{"live_room":[],"live_user":[]}}}"""));
            });
        using var client = new BilibiliClient(handler);
        Assert.Empty((await client.SearchRoomsAsync("音乐", 1, default)).Items);
        Assert.False((await client.SearchRoomsAsync("聊天", 1, default)).HasMore);
        Assert.Equal(4, handler.RequestCount);
        Assert.Empty(client.ExportSession());
    }

    [Theory]
    [InlineData("""{"code":-412}""", -412)]
    [InlineData("""{"code":0,"data":{"v_voucher":"voucher_test"}}""", -352)]
    [InlineData("""{"code":0,"data":{"result":{"live_room":123}}}""", -1)]
    public async Task RestrictionsAndInvalidRepliesDoNotRetryOrBecomeEmptyPages(string json, int code)
    {
        var handler = new ApiHandler();
        handler.Queue(Navigation);
        handler.Queue(json);
        using var client = handler.SignedIn();
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.SearchRoomsAsync("音乐", 1, default));
        Assert.Equal(code, error.Code);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task AccountChangeDiscardsInFlightResults()
    {
        var handler = new ApiHandler();
        using var client = handler.SignedIn();
        handler.Queue(Navigation);
        handler.Queue((_, _) =>
        {
            client.ClearSession();
            return Task.FromResult(ApiHandler.Reply("""{"code":0,"data":{"result":null}}"""));
        });
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.SearchRoomsAsync("音乐", 1, default));
        Assert.Equal(-101, error.Code);
    }

    [Fact]
    public async Task InvalidAndCancelledSearchesDoNotSendRequests()
    {
        var handler = new ApiHandler();
        using var client = new BilibiliClient(handler);
        await Assert.ThrowsAsync<ArgumentException>(() => client.SearchRoomsAsync("  ", 1, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.SearchRoomsAsync("直播", 0, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.SearchRoomsAsync("直播", 1, new CancellationToken(true)));
        Assert.Equal(0, handler.RequestCount);
    }
}
