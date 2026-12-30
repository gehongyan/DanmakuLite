using System.Net;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Protocol;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class LiveApiTests
{
    // 固定导航样例与时刻，直接校验完整查询串，避免在测试中再实现一套签名。
    private const long Timestamp = 1702204169;
    private const string ConnectQuery =
        "?id=567&type=0&web_location=444.8&wts=1702204169&w_rid=584e831c018da2867cf6a03cb5490f1b";
    private const string SendQuery = "?web_location=444.8&wts=1702204169&w_rid=2562f12c1d79cf1a932887ce7598694b";

    private const string Navigation = """
        {"code":0,"data":{"mid":789,"isLogin":true,"wbi_img":{
           "img_url":"https://i0.hdslb.com/images/0123456789abcdef0123456789abcdef.png",
           "sub_url":"https://i0.hdslb.com/images/123456789abcdef0123456789abcdef0.png"
        }}}
        """;

    [Fact]
    public async Task ConnectUsesVerifiedUserAndOnlyTrustedEncryptedServers()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue("""
            {"code":0,"data":{"token":"test-ticket","host_list":[
               {"host":"one.chat.bilibili.com","wss_port":443},
               {"host":"two.chat.bilibili.com","wss_port":9999},
               {"host":"bad.chat.bilibili.com.example.org","wss_port":443},
               {"host":"four.chat.bilibili.com","wss_port":2245},
               {"host":"three.chat.bilibili.com"}
            ]}}
            """);

        using BilibiliClient client = handler.SignedIn(new MessageClock(Timestamp));
        DanmakuConnection connection = await client.GetDanmakuConnectionAsync(567, default);

        Assert.Equal(2, handler.RequestCount);
        (HttpMethod method, Uri uri, Uri? referrer) = handler.Requests[1];
        Assert.Equal(HttpMethod.Get, method);
        Assert.Equal("/xlive/web-room/v1/index/getDanmuInfo", uri.AbsolutePath);
        Assert.Equal(ConnectQuery, uri.Query);
        Assert.Equal("https://live.bilibili.com/567", referrer?.AbsoluteUri);
        Assert.Equal(567, connection.RoomId);
        Assert.Equal(789, connection.UserId);
        Assert.Equal("test-ticket", connection.Token);
        Assert.Equal("test-device", connection.Buvid);
        Assert.Equal(
        [
            "wss://one.chat.bilibili.com/sub",
            "wss://four.chat.bilibili.com:2245/sub",
            "wss://three.chat.bilibili.com/sub"
        ],
            connection.Servers.Select(s => s.AbsoluteUri));
        Assert.DoesNotContain(connection.Token, connection.ToString());
    }

    [Fact]
    public async Task ExpiredAccountCannotFallBackToAnonymousConnection()
    {
        ApiHandler handler = new();
        handler.Queue("""{"code":-101,"data":{"isLogin":false}}""");
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.GetDanmakuConnectionAsync(567, default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task PublicNavigationCanConnectAsGuestWhenAllowed()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation.Replace("\"code\":0", "\"code\":-101").Replace("\"mid\":789,\"isLogin\":true,", ""));
        handler.Queue("""{"code":0,"data":{"token":"test-ticket","host_list":[{"host":"one.chat.bilibili.com"}]}}""");
        using BilibiliClient client = new(handler);
        DanmakuConnection connection = await client.GetDanmakuConnectionAsync(567, default);
        Assert.Equal(0, connection.UserId);
        Assert.Null(connection.Buvid);
    }

    [Fact]
    public async Task GuestCannotSendOrReadPrivateLists()
    {
        ApiHandler handler = new();
        using BilibiliClient client = new(handler);
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.SendAsync(321, "你好", default));
        Assert.Equal(-101, error.Code);
        await Assert.ThrowsAsync<BilibiliException>(() => client.GetEmoticonsAsync(321, default));
        await Assert.ThrowsAsync<BilibiliException>(() => client.GetLiveFollowingsAsync(default));
        await Assert.ThrowsAsync<BilibiliException>(async () =>
        {
            await foreach (IReadOnlyList<Room> _ in client.GetFollowingsAsync(default))
            {
                Assert.Fail("访客不能查看关注列表");
            }
        });
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task MissingCsrfStopsBeforeNavigation()
    {
        ApiHandler handler = new();
        using BilibiliClient client = new(handler);
        client.ImportSession("""[{"Name":"SESSDATA","Value":"test-session"}]""");
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.SendAsync(321, "你好", default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task SendPostsFormExactlyOnceWithSessionAndCsrf()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue("""{"code":0,"data":{"token":"test-ticket","host_list":[{"host":"one.chat.bilibili.com"}]}}""");
        handler.Queue(async (req, ct) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.NotNull(req.RequestUri);
            Assert.Equal("https://api.live.bilibili.com/msg/send", req.RequestUri.GetLeftPart(UriPartial.Path));
            Assert.Equal(SendQuery, req.RequestUri.Query);
            Assert.Equal("https://live.bilibili.com/321", req.Headers.Referrer?.AbsoluteUri);
            Assert.Contains("SESSDATA=test-session", req.Headers.GetValues("Cookie").Single());
            Assert.NotNull(req.Content);
            Assert.Equal("application/x-www-form-urlencoded", req.Content.Headers.ContentType?.MediaType);
            string body = await req.Content.ReadAsStringAsync(ct);
            Dictionary<string, string> form = body.Split('&').Select(pair => pair.Split('=', 2))
                .ToDictionary(parts => parts[0], parts => WebUtility.UrlDecode(parts[1]));
            Assert.Equal("321", form["roomid"]);
            Assert.Equal("你好 &+🎉", form["msg"]);
            Assert.DoesNotContain("dm_type", form.Keys);
            Assert.Equal("1702204169", form["rnd"]);
            Assert.DoesNotContain("w_rid", form.Keys);
            Assert.DoesNotContain("wts", form.Keys);
            Assert.Equal("test-csrf", form["csrf"]);
            Assert.Equal("test-csrf", form["csrf_token"]);
            return ApiHandler.Reply("""{"code":0,"message":"","data":{}}""");
        });
        using BilibiliClient client = handler.SignedIn(new MessageClock(Timestamp));
        await client.GetDanmakuConnectionAsync(321, default);
        int beforeSend = handler.RequestCount;
        await client.SendAsync(321, "你好 &+🎉", default);
        Assert.Equal(beforeSend + 1, handler.RequestCount);
    }

    [Fact]
    public async Task EmoticonsUseTheCurrentRoomAndExcludeLockedMalformedAndDuplicateItems()
    {
        ApiHandler handler = new();
        handler.Queue((req, _) =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal(
                "https://api.live.bilibili.com/xlive/web-ucenter/v2/emoticon/GetEmoticons"
                    + "?platform=android&mobi_app=android&build=8500000&room_id=321",
                req.RequestUri?.AbsoluteUri);
            Assert.Contains("SESSDATA=test-session", req.Headers.GetValues("Cookie").Single());
            Assert.Equal("https://live.bilibili.com/321", req.Headers.Referrer?.AbsoluteUri);
            return Task.FromResult(ApiHandler.Reply("""
                {"code":0,"data":{"data":[
                  {"pkg_name":"通用表情","emoticons":[
                    {"emoji":"鼓掌","perm":1,"emoticon_unique":"official_1","url":"http://i0.hdslb.com/live/1.png"},
                    {"emoji":"未解锁","perm":0,"emoticon_unique":"room_2"},
                    {"emoji":"未知","emoticon_unique":"room_3"},
                    {"emoji":"无标识","perm":1},
                    {"emoji":" ","perm":1,"emoticon_unique":"room_4"},
                    {"emoji":"坏标识","perm":1,"emoticon_unique":"room_\n4"}]},
                  null,{"emoticons":{}},
                  {"pkg_name":"专属","emoticons":[
                    {"emoji":"重复","perm":1,"emoticon_unique":"official_1"},
                    {"emoji":"贴贴","perm":"1","emoticon_unique":"room_5","url":"https://i0.hdslb.com.example.org/x"}]}
                ]}}
                """));
        });
        using BilibiliClient client = handler.SignedIn();
        IReadOnlyList<LiveEmoticon> items = await client.GetEmoticonsAsync(321, default);
        Assert.Equal(["official_1", "room_5"], items.Select(x => x.Unique));
        Assert.Equal([EmoticonCategory.General, EmoticonCategory.Room], items.Select(x => x.Category));
        Assert.Equal(["鼓掌", "贴贴"], items.Select(x => x.Name));
        Assert.Equal(["通用表情", "专属"], items.Select(x => x.Package));
        Assert.Equal("https://i0.hdslb.com/live/1.png", items[0].Url);
        Assert.Null(items[1].Url);
    }

    private const string EmoticonList = """
        {"code":0,"data":{"data":[{"emoticons":[{"perm":1,"emoji":"赞","emoticon_unique":"official_42"}]}]}}
        """;

    [Theory]
    [InlineData("official_42")]
    [InlineData("upower_11_夏日 旅行+比心")]
    public async Task EmoticonPostUsesUniqueIdAndTheNormalSignedSendPathExactlyOnce(string unique)
    {
        ApiHandler handler = new();
        handler.Queue(EmoticonList.Replace("official_42", unique));
        handler.Queue(Navigation, "bili_jct=refreshed");
        handler.Queue(async (req, ct) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.NotNull(req.RequestUri);
            Assert.Equal("/msg/send", req.RequestUri.AbsolutePath);
            Assert.Equal(SendQuery, req.RequestUri.Query);
            Assert.NotNull(req.Content);
            string body = await req.Content.ReadAsStringAsync(ct);
            Dictionary<string, string> form = body.Split('&').Select(pair => pair.Split('=', 2))
                .ToDictionary(parts => parts[0], parts => WebUtility.UrlDecode(parts[1]));
            Assert.Equal("321", form["roomid"]);
            Assert.Equal(unique, form["msg"]);
            Assert.Equal("1", form["dm_type"]);
            Assert.Equal("1702204169", form["rnd"]);
            Assert.Equal("refreshed", form["csrf"]);
            Assert.Equal("refreshed", form["csrf_token"]);
            return ApiHandler.Reply("""{"code":0}""");
        });
        using BilibiliClient client = handler.SignedIn(new MessageClock(Timestamp));
        LiveEmoticon item = Assert.Single(await client.GetEmoticonsAsync(321, default));
        await client.SendEmoticonAsync(321, item, default);
        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task BothTextAndEmoticonPostsUseTheConfirmedRoomStyle()
    {
        ApiHandler handler = new();
        handler.Queue(EmoticonList);
        handler.Queue(Navigation);
        for (int i = 0; i < 2; i++)
        {
            handler.Queue(async (request, ct) =>
            {
                Assert.NotNull(request.Content);
                string body = await request.Content.ReadAsStringAsync(ct);
                Assert.Contains("mode=4", body.Split('&'));
                Assert.Contains("color=66051", body.Split('&'));
                return ApiHandler.Reply("""{"code":0}""");
            });
        }

        using BilibiliClient client = handler.SignedIn(new MessageClock(Timestamp));
        LiveEmoticon item = Assert.Single(await client.GetEmoticonsAsync(321, default));
        DanmakuStyle style = new(0x010203, 4);
        await client.SendAsync(321, "你好", style, default);
        await client.SendEmoticonAsync(321, item, style, default);

        Assert.Equal(4, handler.RequestCount);
    }

    [Fact]
    public async Task LikeReportsTheActualNumberOfClicksWithTheSignedInSession()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.NotNull(request.RequestUri);
            Assert.Equal("/xlive/app-ucenter/v1/like_info_v3/like/likeReportV3", request.RequestUri.AbsolutePath);
            Assert.Equal(SendQuery, request.RequestUri.Query);
            Assert.NotNull(request.Content);
            string[] fields = (await request.Content.ReadAsStringAsync(ct)).Split('&');
            Assert.Contains("room_id=321", fields);
            Assert.Contains("uid=789", fields);
            Assert.Contains("anchor_id=456", fields);
            Assert.Contains("click_time=3", fields);
            Assert.Contains("csrf=test-csrf", fields);
            Assert.Contains("csrf_token=test-csrf", fields);
            return ApiHandler.Reply("""{"code":0}""");
        });
        using BilibiliClient client = handler.SignedIn(new MessageClock(Timestamp));
        await client.Composer.LikeAsync(new ComposerTarget(321, 456, 789), 3, default);

        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task EmoticonCannotBeReusedInAnotherRoomOrSession()
    {
        ApiHandler handler = new();
        handler.Queue(EmoticonList);
        using BilibiliClient client = handler.SignedIn();
        LiveEmoticon item = Assert.Single(await client.GetEmoticonsAsync(321, default));
        await Assert.ThrowsAsync<BilibiliException>(() => client.SendEmoticonAsync(123, item, default));
        client.ImportSession(client.ExportSession());
        await Assert.ThrowsAsync<BilibiliException>(() => client.SendEmoticonAsync(321, item, default));
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task LogoutWhileLoadingDiscardsTheEmoticonList()
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        RequestGate gate = handler.PauseNext(EmoticonList);
        Task request = client.GetEmoticonsAsync(321, default);
        await gate.WaitForRequestAsync();
        client.ClearSession();
        gate.Resume();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() => request);
        Assert.Equal(-101, error.Code);
    }

    [Fact]
    public async Task SendWithoutConnectionFetchesSigningKeyAndUsesUpdatedCsrf()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation, "bili_jct=refreshed");
        handler.Queue(async (req, ct) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.NotNull(req.RequestUri);
            Assert.Equal("/msg/send", req.RequestUri.AbsolutePath);
            Assert.Equal(SendQuery, req.RequestUri.Query);
            Assert.NotNull(req.Content);
            string body = await req.Content.ReadAsStringAsync(ct);
            Assert.Contains("csrf=refreshed", body);
            Assert.Contains("csrf_token=refreshed", body);
            return ApiHandler.Reply("""{"code":0}""");
        });
        using BilibiliClient client = handler.SignedIn(new MessageClock(Timestamp));
        await client.SendAsync(321, "你好", default);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal("https://api.bilibili.com/x/web-interface/nav", handler.Requests[0].Uri.AbsoluteUri);
        Assert.Equal(2, handler.RequestCount);
    }

    [Theory]
    [InlineData(789, -1)]
    [InlineData(123, -101)]
    public async Task MissingKeyOrWrongAccountStopsBeforePost(int userId, int expectedCode)
    {
        ApiHandler handler = new();
        handler.Queue($$$"""{"code":0,"data":{"mid":{{{userId}}},"isLogin":true}}""");
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.SendAsync(321, "你好", default));
        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task SignedOutNavigationCannotAuthorizeSendEvenWithMatchingId()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation.Replace("\"isLogin\":true", "\"isLogin\":false"));
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.SendAsync(321, "你好", default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task LogoutDuringKeyFetchCancelsPendingSend()
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        RequestGate gate = handler.PauseNext(Navigation);
        Task request = client.SendAsync(321, "你好", default);
        await gate.WaitForRequestAsync();
        client.ClearSession();
        gate.Resume();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() => request);
        Assert.Equal(-101, error.Code);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(-352)]
    [InlineData(-429)]
    [InlineData(0)]
    public async Task RejectionDoesNotRetryOrEchoMessageContent(int code)
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue($$"""{"code":{{code}},"message":"discard-me"}""");
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.SendAsync(321, "discard-me", default));
        Assert.Equal(code == 0 ? -1 : code, error.Code);
        Assert.DoesNotContain("discard-me", error.Message);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task AccessDeniedIsDistinctFromRetryableServiceOutage()
    {
        ApiHandler handler = new();
        handler.Queue((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)));
        handler.Queue((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.GetLiveFollowingsAsync(default));
        Assert.Equal(403, error.Code);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetLiveFollowingsAsync(default));
    }
}
