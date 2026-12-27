using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class LoginTests
{
    private const string Created = """
        {"code":0,"data":{"url":"https://passport.bilibili.com/h5-app/passport/login/scan?qrcode_key=testkey",
            "qrcode_key":"testkey"}}
        """;
    private const string Confirmed = """{"code":0,"data":{"code":0}}""";
    private const string SignedIn = """
        {"code":0,"data":{"isLogin":true,"mid":"789","uname":"小松","face":"//i0.hdslb.com/face/1.png"}}
        """;

    [Theory]
    [InlineData("passport.bilibili.com")]
    [InlineData("account.bilibili.com")]
    public async Task LoginPollPreservesOnlyAllowedSessionCookiesAndClearsOnLogout(string host)
    {
        ApiHandler handler = new();
        handler.Queue(Created.Replace("passport.bilibili.com", host));
        handler.Queue("""{"code":0,"data":{"code":86101}}""");
        handler.Queue("""{"code":0,"data":{"code":86090}}""");
        handler.Queue(Confirmed, "SESSDATA=session%2Cexample", "DedeUserID=789", "bili_jct=csrf", "unrelated=discard");
        using BilibiliClient client = new(handler);
        QrLogin qr = await client.CreateQrAsync(default);
        Assert.Equal(host, new Uri(qr.Url).Host);
        Assert.Equal("testkey", qr.Key);
        Assert.DoesNotContain(qr.Key, qr.ToString());
        Assert.Equal(QrState.Waiting, await client.PollQrAsync(qr.Key, default));
        Assert.Equal(QrState.Scanned, await client.PollQrAsync(qr.Key, default));
        Assert.Empty(client.ExportSession());
        Assert.Equal(QrState.Confirmed, await client.PollQrAsync(qr.Key, default));
        string saved = client.ExportSession();
        Assert.DoesNotContain("discard", saved);
        client.ClearSession();
        Assert.Empty(client.ExportSession());
        client.ImportSession(saved);
        handler.Queue((req, _) =>
        {
            Assert.NotNull(req.RequestUri);
            Assert.Equal("https://api.bilibili.com/x/web-interface/nav", req.RequestUri.AbsoluteUri);
            string cookie = Assert.Single(req.Headers.GetValues("Cookie"));
            Assert.Contains("SESSDATA=session%2Cexample", cookie);
            Assert.Contains("bili_jct=csrf", cookie);
            return Task.FromResult(ApiHandler.Reply(SignedIn));
        });
        Assert.Equal(new Account(789, "小松", "https://i0.hdslb.com/face/1.png"), await client.GetAccountAsync(default));
    }

    [Fact]
    public async Task ExpiredScanDoesNotRemovePreviousAccountOrKeepPolling()
    {
        ApiHandler handler = new();
        handler.Queue(Created);
        handler.Queue("""{"code":0,"data":{"code":86038}}""");
        using BilibiliClient client = handler.SignedIn();
        string session = client.ExportSession();
        QrLogin qr = await client.CreateQrAsync(default);
        Assert.Equal(QrState.Expired, await client.PollQrAsync(qr.Key, default));
        Assert.Equal(QrState.Expired, await client.PollQrAsync(qr.Key, default));
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal(session, client.ExportSession());
    }

    [Fact]
    public async Task LateConfirmationCannotRestoreAccountAfterLogout()
    {
        ApiHandler handler = new();
        handler.Queue(Created);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Queue(async (_, ct) =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(ct);
            return ApiHandler.Reply(Confirmed, "SESSDATA=late", "bili_jct=late");
        });
        using BilibiliClient client = new(handler);
        QrLogin qr = await client.CreateQrAsync(default);
        Task<QrState> result = client.PollQrAsync(qr.Key, default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        client.ClearSession();
        release.SetResult();
        Assert.Equal(QrState.Expired, await result);
        Assert.Empty(client.ExportSession());
    }

    [Fact]
    public async Task ConfirmationWithoutRequiredCookiesIsRejected()
    {
        ApiHandler handler = new();
        handler.Queue(Created);
        handler.Queue(Confirmed);
        using BilibiliClient client = new(handler);
        QrLogin qr = await client.CreateQrAsync(default);
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.PollQrAsync(qr.Key, default));
        Assert.Equal(-101, error.Code);
        Assert.Empty(client.ExportSession());
    }

    [Fact]
    public async Task InvalidQrHostDoesNotReachTheDisplay()
    {
        ApiHandler handler = new();
        handler.Queue("""{"code":0,"data":{"url":"https://passport.bilibili.com.example.org/","qrcode_key":"a"}}""");
        using BilibiliClient client = new(handler);
        await Assert.ThrowsAsync<BilibiliException>(() => client.CreateQrAsync(default));
    }

    [Fact]
    public async Task GuestNavigationHasNoAccountAndMismatchedIdentityIsRejected()
    {
        ApiHandler handler = new();
        handler.Queue("""{"code":-101,"data":{"isLogin":false}}""");
        handler.Queue("""{"code":0,"data":{"mid":456}}""");
        using BilibiliClient client = handler.SignedIn();
        Assert.Null(await client.GetAccountAsync(default));
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() => client.GetAccountAsync(default));
        Assert.Equal(-101, error.Code);
    }

    [Fact]
    public void SessionParsingRejectsInvalidOrUnsupportedDataWithoutReportingItsContents()
    {
        using BilibiliClient client = new(new ApiHandler());
        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            client.ImportSession("""[{"Name":"other","Value":"private-marker"}]"""));
        Assert.DoesNotContain("private-marker", error.ToString());
        Assert.Throws<InvalidDataException>(() => client.ImportSession("{"));
        client.ImportSession("""[{"Name":"SESSDATA","Value":"old","ExpiresUtc":"2020-01-01T00:00:00Z"}]""");
        Assert.Empty(client.ExportSession());
    }
}
