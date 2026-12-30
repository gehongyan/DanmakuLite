using System.Net;
using System.Text;
using System.Text.Json;
using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class RoomPresenceTests
{
    private const string Navigation = """
        {"code":0,"data":{"mid":789,"isLogin":true,"wbi_img":{
           "img_url":"https://i0.hdslb.com/images/0123456789abcdef0123456789abcdef.png",
           "sub_url":"https://i0.hdslb.com/images/123456789abcdef0123456789abcdef0.png"
        }}}
        """;
    private const string UserInfo = """{"code":0,"data":{"info":{"uid":789}}}""";
    private const string EntryAccepted = """{"code":0,"data":null}""";
    private const string Success = """{"code":0,"data":{}}""";
    private const string RoomApi = "https://api.live.bilibili.com/xlive/web-room/v1/index/";
    private const string Heartbeat = "https://live-trace.bilibili.com/xlive/rdata-interface/v1/heartbeat/webHeartBeat";
    private const long RoomId = 8765432109;

    [Fact]
    public async Task EntryAndHeartbeatUseTheSameRoomAndSignedInAccount()
    {
        ApiHandler handler = new();
        handler.Queue((req, _) =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.NotNull(req.RequestUri);
            Assert.Equal("https://api.bilibili.com/x/web-interface/nav", req.RequestUri.AbsoluteUri);
            AssertAccount(req, "test-csrf");
            return Task.FromResult(ApiHandler.Reply(Navigation));
        });
        QueueSignedEntry(handler);
        handler.Queue((req, _) =>
        {
            AssertHeartbeat(req, 60);
            return Task.FromResult(ApiHandler.Reply("""{"code":0,"data":{"next_interval":90}}"""));
        });

        await RunUntilLastDelayAsync(handler, 60, 90);
    }

    [Fact]
    public async Task LimitLookupAfterEntryRequestsNoFurtherEffectOrPresence()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        QueueSignedEntry(handler);
        using BilibiliClient client = handler.SignedIn();
        await RunUntilLastDelayAsync(handler, client, 3, 60);

        handler.Queue((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            AssertAccount(request, "test-csrf");
            Assert.Equal($"{RoomApi}getInfoByUser?room_id={RoomId}&not_mock_enter_effect=1",
                request.RequestUri?.AbsoluteUri);
            return Task.FromResult(ApiHandler.Reply(UserInfo));
        });

        Assert.Null(await client.GetDanmakuLimitAsync(RoomId, 789, default));
        Assert.Equal(4, handler.RequestCount);
    }

    [Fact]
    public async Task EntrySharesTheLimitWithoutAnAdditionalRequest()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue("""{"code":0,"data":{"info":{"uid":789},"property":{"danmu":{"length":80}}}}""");
        handler.Queue(EntryAccepted);
        using BilibiliClient client = handler.SignedIn();
        using CancellationTokenSource stop = new();
        TaskCompletionSource<int?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Progress<int?> limit = new(value => result.SetResult(value));
        Progress<string> status = new(_ => entered.TrySetResult());
        Task presence = client.MaintainPresenceAsync(RoomId, 789, status, limit, stop.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(80, await result.Task.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(3, handler.RequestCount);
        }
        finally
        {
            stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => presence);
        }
    }

    [Fact]
    public async Task EntryInitializesTheFullComposerWithoutQueryingAgain()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue("""
            {"code":0,"data":{"info":{"uid":789},"property":{"danmu":{"length":80,"mode":4,"color":66051}},
              "medal":{"curr_show":{"id":17,"name":"夜航","level":9},"is_weared":false}}}
            """);
        handler.Queue(EntryAccepted);
        using BilibiliClient client = handler.SignedIn();
        using CancellationTokenSource stop = new();
        TaskCompletionSource<ComposerProfile> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Progress<ComposerProfile> profile = new(value => received.TrySetResult(value));
        Progress<string> status = new(_ => entered.TrySetResult());
        Task presence = client.MaintainPresenceWithProfileAsync(RoomId, 789, status, profile, stop.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            ComposerProfile result = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(80, result.Length);
            Assert.Equal(new DanmakuStyle(66051, 4), result.Style);
            Assert.Equal("夜航", result.Medals?.Display?.Name);
            Assert.Equal(0, result.Medals?.WornId);
            Assert.Equal(3, handler.RequestCount);
            Assert.Single(handler.Requests, call => call.Uri.AbsolutePath.EndsWith("/getInfoByUser"));
        }
        finally
        {
            stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => presence);
        }
    }

    [Fact]
    public async Task EntryReusesDanmakuSignerAndReadsLatestCsrfAfterUserInfo()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue("""{"code":0,"data":{"token":"test-ticket","host_list":[{"host":"one.chat.bilibili.com"}]}}""");
        using BilibiliClient client = handler.SignedIn();
        await client.GetDanmakuConnectionAsync(RoomId, default);
        QueueSignedEntry(handler, "refreshed-csrf");
        await RunUntilLastDelayAsync(handler, client, 4, 60);
    }

    [Theory]
    [InlineData("15", 15)]
    [InlineData("3600", 3600)]
    [InlineData("14", 60)]
    [InlineData("3601", 60)]
    [InlineData("null", 60)]
    public async Task NextIntervalUsesOnlyValuesWithinBounds(string interval, int seconds)
    {
        ApiHandler handler = new();
        QueueAcceptedEntry(handler);
        handler.Queue($$$"""{"code":0,"data":{"next_interval":{{{interval}}}}}""");
        await RunUntilLastDelayAsync(handler, 60, seconds);
    }

    [Fact]
    public async Task UnconfirmedEntryDoesNotRepeatThePostOrStartHeartbeats()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue(UserInfo);
        handler.Queue((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        using BilibiliClient client = handler.SignedIn();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), (_, _) => Task.CompletedTask, default));
        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task TemporaryOutageWaitsForTheNextHeartbeatWithoutRepeatingEntry()
    {
        ApiHandler handler = new();
        QueueAcceptedEntry(handler);
        handler.Queue("""{"code":0,"data":{"next_interval":45}}""");
        handler.Queue((req, _) =>
        {
            AssertHeartbeat(req, 45);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        });
        handler.Queue((req, _) =>
        {
            AssertHeartbeat(req, 45);
            return Task.FromResult(ApiHandler.Reply(Success));
        });
        await RunUntilLastDelayAsync(handler, 60, 45, 45, 60);
    }

    [Fact]
    public async Task CancellationBeforeEntryMakesNoRequest()
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), new CancellationToken(true)));
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task CancellationWhileLoadingUserInfoStopsBeforeEntryPost()
    {
        using CancellationTokenSource stop = new();
        ApiHandler handler = new();
        handler.Queue(Navigation);
        RequestGate gate = handler.PauseNext(UserInfo);
        using BilibiliClient client = handler.SignedIn();
        Task presence = client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), stop.Token);
        await gate.WaitForRequestAsync();
        await stop.CancelAsync();
        gate.Resume();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => presence);
        Assert.Equal(2, handler.RequestCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("""[{"Name":"SESSDATA","Value":"test-session"},{"Name":"DedeUserID","Value":"789"}]""")]
    [InlineData(
        """[{"Name":"SESSDATA","Value":"other"},{"Name":"bili_jct","Value":"other"},"""
            + """{"Name":"DedeUserID","Value":"456"}]""")]
    public async Task MissingOrMismatchedLoginStopsBeforeEntry(string session)
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        client.ImportSession(session);
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task NavigationMustMatchRequestedUserEvenWithoutUserIdCookie()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation.Replace("\"mid\":789", "\"mid\":456"));
        using BilibiliClient client = new(handler);
        client.ImportSession(
            """[{"Name":"SESSDATA","Value":"test-session"},{"Name":"bili_jct","Value":"test-csrf"}]""");
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("""{"code":0,"data":{"info":{"uid":456}}}""", -101)]
    [InlineData("""{"code":0,"data":{"info":{"uid":0}}}""", -101)]
    [InlineData("""{"code":0,"data":{}}""", -1)]
    [InlineData("""{"code":-101,"data":null}""", -101)]
    public async Task InvalidRoomIdentityStopsBeforeEntryPost(string reply, int code)
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue(reply);
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), default));
        Assert.Equal(code, error.Code);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task SessionChangeWhileLoadingUserInfoStopsBeforeEntryPost()
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        handler.Queue(Navigation);
        RequestGate gate = handler.PauseNext(UserInfo);
        Task request = client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), default);
        await gate.WaitForRequestAsync();
        client.ImportSession(client.ExportSession());
        gate.Resume();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() => request);
        Assert.Equal(-101, error.Code);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task ReplacingTheSessionBetweenHeartbeatsStopsTheOldLoop()
    {
        ApiHandler handler = new();
        QueueAcceptedEntry(handler);
        handler.Queue(Success);
        using BilibiliClient client = handler.SignedIn();
        RequestGate heartbeat = new();
        Task presence = client.MaintainPresenceAsync(
            RoomId, 789, new Progress<string>(),
            (_, token) => handler.RequestCount == 4 ? heartbeat.PauseAsync(token) : Task.CompletedTask, default);
        await heartbeat.WaitForRequestAsync();
        client.ImportSession(client.ExportSession());
        heartbeat.Resume();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() => presence);
        Assert.Equal(-101, error.Code);
        Assert.Equal(4, handler.RequestCount);
    }

    [Theory]
    [InlineData(false, -352)]
    [InlineData(true, -101)]
    [InlineData(true, -429)]
    public async Task RejectionStopsWithoutRetry(bool afterEntry, int code)
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue(UserInfo);
        if (afterEntry)
        {
            handler.Queue(EntryAccepted);
        }

        handler.Queue($$"""{"code":{{code}},"message":"discard-me"}""");
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), (_, _) => Task.CompletedTask, default));
        Assert.Equal(code, error.Code);
        Assert.DoesNotContain("discard-me", error.Message);
        Assert.Equal(afterEntry ? 4 : 3, handler.RequestCount);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task VoucherOnUserInfoEntryOrHeartbeatStopsEvenWithSuccessCode(int rejectedRequest)
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        if (rejectedRequest > 2)
        {
            handler.Queue(UserInfo);
        }

        if (rejectedRequest > 3)
        {
            handler.Queue(EntryAccepted);
        }

        handler.Queue("""{"code":0,"data":{"v_voucher":"discard-me"}}""");
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), (_, _) => Task.CompletedTask, default));
        Assert.Equal(-352, error.Code);
        Assert.DoesNotContain("discard-me", error.Message);
        Assert.Equal(rejectedRequest, handler.RequestCount);
    }

    private static void QueueAcceptedEntry(ApiHandler handler)
    {
        handler.Queue(Navigation);
        handler.Queue(UserInfo);
        handler.Queue(EntryAccepted);
    }

    private static void QueueSignedEntry(ApiHandler handler, string? refreshedCsrf = null)
    {
        handler.Queue((req, _) =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.NotNull(req.RequestUri);
            Assert.Equal(RoomApi + "getInfoByUser", req.RequestUri.GetLeftPart(UriPartial.Path));
            Assert.Equal($"https://live.bilibili.com/{RoomId}", req.Headers.Referrer?.AbsoluteUri);
            AssertAccount(req, "test-csrf");
            Dictionary<string, string> query = SignedQuery(req);
            Assert.Equal(["from", "not_mock_enter_effect", "room_id", "w_rid", "web_location", "wts"],
                query.Keys.Order(StringComparer.Ordinal));
            Assert.Equal("8765432109", query["room_id"]);
            Assert.Equal("0", query["from"]);
            Assert.Equal("0", query["not_mock_enter_effect"]);
            Assert.Equal("0.0", query["web_location"]);
            return Task.FromResult(refreshedCsrf is null
                ? ApiHandler.Reply(UserInfo)
                : ApiHandler.Reply(UserInfo, $"bili_jct={refreshedCsrf}"));
        });
        handler.Queue(async (req, ct) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.NotNull(req.RequestUri);
            Assert.Equal(RoomApi + "roomEntryAction", req.RequestUri.GetLeftPart(UriPartial.Path));
            Assert.Equal($"https://live.bilibili.com/{RoomId}", req.Headers.Referrer?.AbsoluteUri);
            Assert.Equal("https://live.bilibili.com", req.Headers.GetValues("Origin").Single());
            string csrf = refreshedCsrf ?? "test-csrf";
            AssertAccount(req, csrf);
            Dictionary<string, string> query = SignedQuery(req);
            Assert.Equal(["csrf", "w_rid", "wts"], query.Keys.Order(StringComparer.Ordinal));
            Assert.Equal(csrf, query["csrf"]);
            Assert.NotNull(req.Content);
            Assert.Equal("application/json", req.Content.Headers.ContentType?.MediaType);
            using JsonDocument document = JsonDocument.Parse(await req.Content.ReadAsStringAsync(ct));
            JsonElement body = document.RootElement;
            Assert.Equal(
            [
                "platform",
                "room_id"
            ], body.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal(RoomId, body.GetProperty("room_id").GetInt64());
            Assert.Equal("pc", body.GetProperty("platform").GetString());
            return ApiHandler.Reply(EntryAccepted);
        });
    }

    private static void AssertAccount(HttpRequestMessage req, string csrf)
    {
        string cookies = req.Headers.GetValues("Cookie").Single();
        Assert.Contains("SESSDATA=test-session", cookies);
        Assert.Contains("DedeUserID=789", cookies);
        Assert.Contains($"bili_jct={csrf}", cookies);
    }

    private static Dictionary<string, string> SignedQuery(HttpRequestMessage req)
    {
        Assert.NotNull(req.RequestUri);
        Dictionary<string, string> query = Parameters(req.RequestUri.Query[1..]);
        Assert.Matches("^[0-9a-f]{32}$", query["w_rid"]);
        Assert.Matches("^[0-9]+$", query["wts"]);
        return query;
    }

    private static void AssertHeartbeat(HttpRequestMessage req, int seconds)
    {
        Assert.Equal(HttpMethod.Get, req.Method);
        Assert.NotNull(req.RequestUri);
        Assert.Equal(Heartbeat, req.RequestUri.GetLeftPart(UriPartial.Path));
        Assert.Equal($"https://live.bilibili.com/{RoomId}", req.Headers.Referrer?.AbsoluteUri);
        Assert.Contains("SESSDATA=test-session", req.Headers.GetValues("Cookie").Single());
        Dictionary<string, string> query = Parameters(req.RequestUri.Query[1..]);
        Assert.Equal("web", query["pf"]);
        Assert.Equal($"{seconds}|8765432109|1|0", Encoding.UTF8.GetString(Convert.FromBase64String(query["hb"])));
        Assert.DoesNotContain("test-csrf", req.RequestUri.Query);
    }

    private static Dictionary<string, string> Parameters(string encoded) =>
        encoded.Split('&').Select(pair => pair.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => WebUtility.UrlDecode(parts[1]));

    private static async Task RunUntilLastDelayAsync(ApiHandler handler, params int[] seconds)
    {
        using BilibiliClient client = handler.SignedIn();
        await RunUntilLastDelayAsync(handler, client, 3, seconds);
    }

    private static async Task RunUntilLastDelayAsync(ApiHandler handler, BilibiliClient client, int entryRequestCount,
        params int[] seconds)
    {
        using CancellationTokenSource stop = new();
        int index = 0;
        Task Delay(TimeSpan duration, CancellationToken ct)
        {
            Assert.Equal(stop.Token, ct);
            Assert.Equal(entryRequestCount + index, handler.RequestCount);
            Assert.Equal(TimeSpan.FromSeconds(seconds[index++]), duration);
            if (index < seconds.Length)
            {
                return Task.CompletedTask;
            }

            stop.Cancel();
            return Task.FromCanceled(ct);
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), Delay, stop.Token));
        Assert.Equal(seconds.Length, index);
        Assert.Equal(entryRequestCount + seconds.Length - 1, handler.RequestCount);
    }
}
