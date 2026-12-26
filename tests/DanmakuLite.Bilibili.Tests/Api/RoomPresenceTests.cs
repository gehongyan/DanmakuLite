using System.Net;
using System.Text;
using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class RoomPresenceTests
{
    private const string Success = """{"code":0,"data":{}}""";
    private const string Heartbeat = "https://live-trace.bilibili.com/xlive/rdata-interface/v1/heartbeat/webHeartBeat";
    private const long RoomId = 8765432109;

    [Fact]
    public async Task EntryAndHeartbeatUseTheSameRoomAndSignedInAccount()
    {
        var handler = new ApiHandler();
        handler.Queue(async (req, ct) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("https://api.live.bilibili.com/xlive/web-room/v1/index/roomEntryAction", req.RequestUri!.AbsoluteUri);
            Assert.Equal($"https://live.bilibili.com/{RoomId}", req.Headers.Referrer!.AbsoluteUri);
            Assert.Contains("SESSDATA=test-session", req.Headers.GetValues("Cookie").Single());
            Assert.Equal("application/x-www-form-urlencoded", req.Content!.Headers.ContentType!.MediaType);
            var form = Parameters(await req.Content.ReadAsStringAsync(ct));
            Assert.Equal("8765432109", form["room_id"]);
            Assert.Equal("pc", form["platform"]);
            Assert.Equal("test-csrf", form["csrf"]);
            Assert.Equal("test-csrf", form["csrf_token"]);
            return ApiHandler.Reply(Success);
        });
        handler.Queue((req, _) =>
        {
            AssertHeartbeat(req, 60);
            return Task.FromResult(ApiHandler.Reply("""{"code":0,"data":{"next_interval":90}}"""));
        });

        await RunUntilLastDelayAsync(handler, 60, 90);
    }

    [Theory]
    [InlineData("15", 15)]
    [InlineData("3600", 3600)]
    [InlineData("14", 60)]
    [InlineData("3601", 60)]
    [InlineData("null", 60)]
    public async Task NextIntervalUsesOnlyValuesWithinBounds(string interval, int seconds)
    {
        var handler = new ApiHandler();
        handler.Queue(Success);
        handler.Queue($$$"""{"code":0,"data":{"next_interval":{{{interval}}}}}""");
        await RunUntilLastDelayAsync(handler, 60, seconds);
    }

    [Fact]
    public async Task UnconfirmedEntryDoesNotRepeatThePostOrStartHeartbeats()
    {
        var handler = new ApiHandler();
        handler.Queue((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        using var client = handler.SignedIn();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), default, (_, _) => Task.CompletedTask));
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task TemporaryOutageWaitsForTheNextHeartbeatWithoutRepeatingEntry()
    {
        var handler = new ApiHandler();
        handler.Queue(Success);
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
        var handler = new ApiHandler();
        using var client = handler.SignedIn();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), new CancellationToken(true)));
        Assert.Equal(0, handler.RequestCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("""[{"Name":"SESSDATA","Value":"test-session"},{"Name":"DedeUserID","Value":"789"}]""")]
    [InlineData("""[{"Name":"SESSDATA","Value":"other"},{"Name":"bili_jct","Value":"other"},{"Name":"DedeUserID","Value":"456"}]""")]
    public async Task MissingOrMismatchedLoginStopsBeforeEntry(string session)
    {
        var handler = new ApiHandler();
        using var client = handler.SignedIn();
        client.ImportSession(session);
        var error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), default));
        Assert.Equal(-101, error.Code);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task ReplacingTheSessionBetweenHeartbeatsStopsTheOldLoop()
    {
        var handler = new ApiHandler();
        handler.Queue(Success);
        handler.Queue(Success);
        using var client = handler.SignedIn();
        var error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), default, (_, _) =>
            {
                if (handler.RequestCount == 2) client.ImportSession(client.ExportSession());
                return Task.CompletedTask;
            }));
        Assert.Equal(-101, error.Code);
        Assert.Equal(2, handler.RequestCount);
    }

    [Theory]
    [InlineData(false, -352)]
    [InlineData(true, -101)]
    [InlineData(true, -429)]
    public async Task RejectionStopsWithoutRetry(bool afterEntry, int code)
    {
        var handler = new ApiHandler();
        if (afterEntry) handler.Queue(Success);
        handler.Queue($$"""{"code":{{code}},"message":"discard-me"}""");
        using var client = handler.SignedIn();
        var error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), default, (_, _) => Task.CompletedTask));
        Assert.Equal(code, error.Code);
        Assert.DoesNotContain("discard-me", error.Message);
        Assert.Equal(afterEntry ? 2 : 1, handler.RequestCount);
    }

    private static void AssertHeartbeat(HttpRequestMessage req, int seconds)
    {
        Assert.Equal(HttpMethod.Get, req.Method);
        Assert.Equal(Heartbeat, req.RequestUri!.GetLeftPart(UriPartial.Path));
        Assert.Equal($"https://live.bilibili.com/{RoomId}", req.Headers.Referrer!.AbsoluteUri);
        Assert.Contains("SESSDATA=test-session", req.Headers.GetValues("Cookie").Single());
        var query = Parameters(req.RequestUri.Query[1..]);
        Assert.Equal("web", query["pf"]);
        Assert.Equal($"{seconds}|8765432109|1|0", Encoding.UTF8.GetString(Convert.FromBase64String(query["hb"])));
        Assert.DoesNotContain("test-csrf", req.RequestUri.Query);
    }

    private static Dictionary<string, string> Parameters(string encoded) =>
        encoded.Split('&').Select(pair => pair.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => WebUtility.UrlDecode(parts[1]));

    private static async Task RunUntilLastDelayAsync(ApiHandler handler, params int[] seconds)
    {
        using var client = handler.SignedIn();
        using var stop = new CancellationTokenSource();
        int index = 0;
        Task Delay(TimeSpan duration, CancellationToken ct)
        {
            Assert.Equal(stop.Token, ct);
            Assert.Equal(index + 1, handler.RequestCount);
            Assert.Equal(TimeSpan.FromSeconds(seconds[index++]), duration);
            if (index < seconds.Length) return Task.CompletedTask;
            stop.Cancel();
            return Task.FromCanceled(ct);
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.MaintainPresenceAsync(RoomId, 789, new Progress<string>(), stop.Token, Delay));
        Assert.Equal(seconds.Length, index);
        Assert.Equal(seconds.Length, handler.RequestCount);
    }
}
