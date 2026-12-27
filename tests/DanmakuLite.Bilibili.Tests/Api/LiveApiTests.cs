using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed partial class LiveApiTests
{
    private const string Navigation = """
        {"code":0,"data":{"mid":789,"isLogin":true,"wbi_img":{
           "img_url":"https://i0.hdslb.com/images/0123456789abcdef0123456789abcdef.png",
           "sub_url":"https://i0.hdslb.com/images/123456789abcdef0123456789abcdef0.png"
        }}}
        """;

    [Fact]
    public async Task ConnectUsesVerifiedUserAndOnlyTrustedEncryptedServers()
    {
        var handler = new ApiHandler();
        handler.Queue(Navigation);
        handler.Queue((req, _) =>
        {
            Assert.Equal("/xlive/web-room/v1/index/getDanmuInfo", req.RequestUri!.AbsolutePath);
            AssertSignedQuery(req.RequestUri, "id=567&type=0&web_location=444.8");
            Assert.Equal("https://live.bilibili.com/567", req.Headers.Referrer!.AbsoluteUri);
            return Task.FromResult(ApiHandler.Reply("""
                {"code":0,"data":{"token":"test-ticket","host_list":[
                   {"host":"one.chat.bilibili.com","wss_port":443},
                   {"host":"two.chat.bilibili.com","wss_port":9999},
                   {"host":"bad.chat.bilibili.com.example.org","wss_port":443},
                   {"host":"four.chat.bilibili.com","wss_port":2245},
                   {"host":"three.chat.bilibili.com"}
                ]}}
                """));
        });

        using var client = handler.SignedIn();
        var connection = await client.GetDanmakuConnectionAsync(567, default);
        Assert.Equal(567, connection.RoomId);
        Assert.Equal(789, connection.UserId);
        Assert.Equal("test-ticket", connection.Token);
        Assert.Equal("test-device", connection.Buvid);
        Assert.Equal(["wss://one.chat.bilibili.com/sub", "wss://four.chat.bilibili.com:2245/sub", "wss://three.chat.bilibili.com/sub"],
            connection.Servers.Select(s => s.AbsoluteUri));
        Assert.DoesNotContain(connection.Token, connection.ToString());
    }

    [Fact]
    public async Task ExpiredAccountCannotFallBackToAnonymousConnection()
    {
        var handler = new ApiHandler();
        handler.Queue("""{"code":-101,"data":{"isLogin":false}}""");
        using var client = handler.SignedIn();
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.GetDanmakuConnectionAsync(567, default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task PublicNavigationCanConnectAsGuestWhenAllowed()
    {
        var handler = new ApiHandler();
        handler.Queue(Navigation.Replace("\"code\":0", "\"code\":-101").Replace("\"mid\":789,\"isLogin\":true,", ""));
        handler.Queue("""{"code":0,"data":{"token":"test-ticket","host_list":[{"host":"one.chat.bilibili.com"}]}}""");
        using var client = new BilibiliClient(handler);
        var connection = await client.GetDanmakuConnectionAsync(567, default);
        Assert.Equal(0, connection.UserId);
        Assert.Null(connection.Buvid);
    }

    [Fact]
    public async Task GuestCannotSendOrReadPrivateLists()
    {
        var handler = new ApiHandler();
        using var client = new BilibiliClient(handler);
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.SendAsync(321, "你好", default));
        Assert.Equal(-101, error.Code);
        await Assert.ThrowsAsync<BilibiliException>(() => client.GetEmoticonsAsync(321, default));
        await Assert.ThrowsAsync<BilibiliException>(() => client.GetLiveFollowingsAsync(default));
        await Assert.ThrowsAsync<BilibiliException>(async () =>
        {
            await foreach (var _ in client.GetFollowingsAsync(default)) Assert.Fail("访客不能查看关注列表");
        });
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task MissingCsrfStopsBeforeNavigation()
    {
        var handler = new ApiHandler();
        using var client = new BilibiliClient(handler);
        client.ImportSession("""[{"Name":"SESSDATA","Value":"test-session"}]""");
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.SendAsync(321, "你好", default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task SendPostsFormExactlyOnceWithSessionAndCsrf()
    {
        var handler = new ApiHandler();
        handler.Queue(Navigation);
        handler.Queue("""{"code":0,"data":{"token":"test-ticket","host_list":[{"host":"one.chat.bilibili.com"}]}}""");
        handler.Queue(async (req, ct) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("https://api.live.bilibili.com/msg/send", req.RequestUri!.GetLeftPart(UriPartial.Path));
            var timestamp = AssertSignedQuery(req.RequestUri, "web_location=444.8");
            Assert.Equal("https://live.bilibili.com/321", req.Headers.Referrer!.AbsoluteUri);
            Assert.Contains("SESSDATA=test-session", req.Headers.GetValues("Cookie").Single());
            Assert.Equal("application/x-www-form-urlencoded", req.Content!.Headers.ContentType!.MediaType);
            var body = await req.Content.ReadAsStringAsync(ct);
            var form = body.Split('&').Select(pair => pair.Split('=', 2))
                .ToDictionary(parts => parts[0], parts => WebUtility.UrlDecode(parts[1]));
            Assert.Equal("321", form["roomid"]);
            Assert.Equal("你好 &+🎉", form["msg"]);
            Assert.DoesNotContain("dm_type", form.Keys);
            Assert.Equal(timestamp, form["rnd"]);
            Assert.DoesNotContain("w_rid", form.Keys);
            Assert.DoesNotContain("wts", form.Keys);
            Assert.Equal("test-csrf", form["csrf"]);
            Assert.Equal("test-csrf", form["csrf_token"]);
            return ApiHandler.Reply("""{"code":0,"message":"","data":{}}""");
        });
        using var client = handler.SignedIn();
        await client.GetDanmakuConnectionAsync(321, default);
        var beforeSend = handler.RequestCount;
        await client.SendAsync(321, "你好 &+🎉", default);
        Assert.Equal(beforeSend + 1, handler.RequestCount);
    }

    [Fact]
    public async Task EmoticonsUseTheCurrentRoomAndExcludeLockedMalformedAndDuplicateItems()
    {
        var handler = new ApiHandler();
        handler.Queue((req, _) =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal("https://api.live.bilibili.com/xlive/web-ucenter/v2/emoticon/GetEmoticons?platform=android&mobi_app=android&build=8500000&room_id=321",
                req.RequestUri!.AbsoluteUri);
            Assert.Contains("SESSDATA=test-session", req.Headers.GetValues("Cookie").Single());
            Assert.Equal("https://live.bilibili.com/321", req.Headers.Referrer!.AbsoluteUri);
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
        using var client = handler.SignedIn();
        var items = await client.GetEmoticonsAsync(321, default);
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
        var handler = new ApiHandler();
        handler.Queue(EmoticonList.Replace("official_42", unique));
        handler.Queue(Navigation, "bili_jct=refreshed");
        handler.Queue(async (req, ct) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("/msg/send", req.RequestUri!.AbsolutePath);
            var timestamp = AssertSignedQuery(req.RequestUri, "web_location=444.8");
            var body = await req.Content!.ReadAsStringAsync(ct);
            var form = body.Split('&').Select(pair => pair.Split('=', 2))
                .ToDictionary(parts => parts[0], parts => WebUtility.UrlDecode(parts[1]));
            Assert.Equal("321", form["roomid"]);
            Assert.Equal(unique, form["msg"]);
            Assert.Equal("1", form["dm_type"]);
            Assert.Equal(timestamp, form["rnd"]);
            Assert.Equal("refreshed", form["csrf"]);
            Assert.Equal("refreshed", form["csrf_token"]);
            return ApiHandler.Reply("""{"code":0}""");
        });
        using var client = handler.SignedIn();
        var item = Assert.Single(await client.GetEmoticonsAsync(321, default));
        await client.SendEmoticonAsync(321, item, default);
        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task EmoticonCannotBeReusedInAnotherRoomOrSession()
    {
        var handler = new ApiHandler();
        handler.Queue(EmoticonList);
        using var client = handler.SignedIn();
        var item = Assert.Single(await client.GetEmoticonsAsync(321, default));
        await Assert.ThrowsAsync<BilibiliException>(() => client.SendEmoticonAsync(123, item, default));
        client.ImportSession(client.ExportSession());
        await Assert.ThrowsAsync<BilibiliException>(() => client.SendEmoticonAsync(321, item, default));
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task LogoutWhileLoadingDiscardsTheEmoticonList()
    {
        var handler = new ApiHandler();
        using var client = handler.SignedIn();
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
        var handler = new ApiHandler();
        handler.Queue(Navigation, "bili_jct=refreshed");
        handler.Queue(async (req, ct) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("/msg/send", req.RequestUri!.AbsolutePath);
            AssertSignedQuery(req.RequestUri, "web_location=444.8");
            var body = await req.Content!.ReadAsStringAsync(ct);
            Assert.Contains("csrf=refreshed", body);
            Assert.Contains("csrf_token=refreshed", body);
            return ApiHandler.Reply("""{"code":0}""");
        });
        using var client = handler.SignedIn();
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
        var handler = new ApiHandler();
        handler.Queue($$$"""{"code":0,"data":{"mid":{{{userId}}},"isLogin":true}}""");
        using var client = handler.SignedIn();
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.SendAsync(321, "你好", default));
        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task SignedOutNavigationCannotAuthorizeSendEvenWithMatchingId()
    {
        var handler = new ApiHandler();
        handler.Queue(Navigation.Replace("\"isLogin\":true", "\"isLogin\":false"));
        using var client = handler.SignedIn();
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.SendAsync(321, "你好", default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task LogoutDuringKeyFetchCancelsPendingSend()
    {
        var handler = new ApiHandler();
        using var client = handler.SignedIn();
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
        var handler = new ApiHandler();
        handler.Queue(Navigation);
        handler.Queue($$"""{"code":{{code}},"message":"discard-me"}""");
        using var client = handler.SignedIn();
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.SendAsync(321, "discard-me", default));
        Assert.Equal(code == 0 ? -1 : code, error.Code);
        Assert.DoesNotContain("discard-me", error.Message);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task AccessDeniedIsDistinctFromRetryableServiceOutage()
    {
        var handler = new ApiHandler();
        handler.Queue((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)));
        handler.Queue((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        using var client = handler.SignedIn();
        var error = await Assert.ThrowsAsync<BilibiliException>(() => client.GetLiveFollowingsAsync(default));
        Assert.Equal(403, error.Code);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetLiveFollowingsAsync(default));
    }

    [GeneratedRegex(@"&wts=([0-9]{10})&w_rid=")]
    private static partial Regex TimestampPattern();

    private static string AssertSignedQuery(Uri uri, string parameters)
    {
        Match match = TimestampPattern().Match(uri.Query);
        Assert.True(match.Success, uri.Query);
        var timestamp = match.Groups[1].Value;
        var query = $"{parameters}&wts={timestamp}";
        // Precomputed from the two image names in the Navigation fixture.
        const string key = "f0226871f3afb3e4bc5229b3dce8c7ad";
        var digest = MD5.HashData(Encoding.UTF8.GetBytes(query + key));
        Assert.Equal($"?{query}&w_rid={Convert.ToHexStringLower(digest)}", uri.Query);
        return timestamp;
    }
}
