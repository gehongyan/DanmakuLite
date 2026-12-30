using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class DanmakuLimitTests
{
    private const long Room = 8765432109;
    private const string Info = """
        {"code":0,"data":{"info":{"uid":789},"property":{"danmu":{"length":80}}}}
        """;

    [Fact]
    public async Task LimitLookupRequestsNoEntryEffectForTheSelectedRoomAndSendingSession()
    {
        ApiHandler handler = new();
        handler.Queue((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            const string endpoint = "https://api.live.bilibili.com/xlive/web-room/v1/index/getInfoByUser";
            Assert.Equal($"{endpoint}?room_id={Room}&not_mock_enter_effect=1", request.RequestUri?.AbsoluteUri);
            Assert.Equal($"https://live.bilibili.com/{Room}", request.Headers.Referrer?.AbsoluteUri);
            Assert.Contains("SESSDATA=test-session", Assert.Single(request.Headers.GetValues("Cookie")));
            return Task.FromResult(ApiHandler.Reply(Info));
        });
        using BilibiliClient client = handler.SignedIn();
        Assert.Equal(80, await client.GetDanmakuLimitAsync(Room, 789, default));
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("\"40\"", 40)]
    [InlineData("1", 1)]
    [InlineData("0", null)]
    [InlineData("-1", null)]
    [InlineData("0.5", null)]
    [InlineData("null", null)]
    [InlineData("2147483648", null)]
    [InlineData("\"invalid\"", null)]
    public async Task OnlyPositiveIntegralLimitsAreUsed(string raw, int? expected)
    {
        ApiHandler handler = new();
        handler.Queue(Info.Replace(":80", ":" + raw));
        using BilibiliClient client = handler.SignedIn();
        Assert.Equal(expected, await client.GetDanmakuLimitAsync(Room, 789, default));
    }

    [Fact]
    public async Task GuestMismatchedAccountAndCancelledRequestDoNotContactTheServer()
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetDanmakuLimitAsync(Room, 789, new CancellationToken(true)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetDanmakuLimitAsync(0, 789, default));
        await Assert.ThrowsAsync<BilibiliException>(() => client.GetDanmakuLimitAsync(Room, 123, default));
        client.ClearSession();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.GetDanmakuLimitAsync(Room, 789, default));
        Assert.Equal(-101, error.Code);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("""{"code":-101}""", -101)]
    [InlineData("""{"code":0,"data":{"v_voucher":"test"}}""", -352)]
    [InlineData("""{"code":0,"data":{"info":{"uid":1},"property":{"danmu":{"length":80}}}}""", -101)]
    [InlineData("""{"code":0,"data":{"property":{"danmu":{"length":80}}}}""", -1)]
    public async Task UnexpectedIdentityOrRejectedReplyDoesNotSupplyALimit(string json, int code)
    {
        ApiHandler handler = new();
        handler.Queue(json);
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.GetDanmakuLimitAsync(Room, 789, default));
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task SigningInAgainInvalidatesTheFirstSessionEvenForTheSameUser()
    {
        ApiHandler handler = new();
        RequestGate gate = handler.PauseNext(Info);
        using BilibiliClient client = handler.SignedIn();
        Task<int?> pending = client.GetDanmakuLimitAsync(Room, 789, default);
        await gate.WaitForRequestAsync();
        client.ImportSession(client.ExportSession());
        gate.Resume();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() => pending);
        Assert.Equal(-101, error.Code);
    }
}
