using System.Buffers.Binary;
using System.Net;
using System.Text.Json;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Audio;
using DanmakuLite.Bilibili.Tests.Api;

namespace DanmakuLite.Bilibili.Tests.Audio;

public sealed class LiveVoiceTests
{
    private const string Navigation = """
        {"code":0,"data":{"mid":789,"isLogin":true,"wbi_img":{
          "img_url":"https://i0.hdslb.com/images/0123456789abcdef0123456789abcdef.png",
          "sub_url":"https://i0.hdslb.com/images/123456789abcdef0123456789abcdef0.png"
        }}}
        """;
    private const string Play = """
        {"code":0,"data":{"room_id":321,"live_status":1,"playurl_info":{"playurl":{"stream":[
          {"protocol_name":"http_stream","format":[{"format_name":"flv","codec":[
            {"current_qn":400,"base_url":"/live-bvc/voice.flv","url_info":[
              {"host":"https://two.bilivideo.cn","extra":"?test=second"}]},
            {"current_qn":80,"base_url":"/live-bvc/voice.flv?","url_info":[
              {"host":"https://one.bilivideo.com","extra":"test=first"}]}
          ]}]}]}}}}
        """;

    [Fact]
    public void LowBandwidthFlvComesFirstAndQuerySeparatorsArePreserved()
    {
        using JsonDocument info = JsonDocument.Parse(Play);
        IEnumerable<Uri> sources = LiveVoice.Sources(info.RootElement.GetProperty("data"), 321);
        Assert.Equal(["https://one.bilivideo.com/live-bvc/voice.flv?test=first",
            "https://two.bilivideo.cn/live-bvc/voice.flv?test=second"], sources.Select(s => s.AbsoluteUri));
    }

    [Theory]
    [InlineData("https://one.bilivideo.com.evil.example")]
    [InlineData("https://onebilivideo.com")]
    [InlineData("https://me@one.bilivideo.com")]
    [InlineData("https://one.bilivideo.com:8080")]
    [InlineData("https://127.0.0.1")]
    [InlineData("http://one.bilivideo.com")]
    [InlineData("file:///tmp/media")]
    public void UntrustedHostsNeverReachMediaClient(string host)
    {
        string invalid = Play.Replace("https://one.bilivideo.com", host).Replace("https://two.bilivideo.cn", host);
        using JsonDocument info = JsonDocument.Parse(invalid);
        Assert.Empty(LiveVoice.Sources(info.RootElement.GetProperty("data"), 321));
    }

    [Theory]
    [InlineData("http_stream", "http_hls")]
    [InlineData("flv", "m3u8")]
    [InlineData("/live-bvc/voice.flv", "//evil.example/live.flv")]
    [InlineData("\"live_status\":1", "\"live_status\":0")]
    [InlineData("\"room_id\":321", "\"room_id\":322")]
    [InlineData("\"live_status\":1", "\"live_status\":1,\"encrypted\":true")]
    [InlineData("\"live_status\":1", "\"live_status\":1,\"is_locked\":1")]
    [InlineData("\"live_status\":1", "\"live_status\":1,\"is_hidden\":true")]
    [InlineData("\"current_qn\":", "\"drm_tech_type\":2,\"current_qn\":")]
    [InlineData("\"current_qn\":", "\"is_drm\":true,\"current_qn\":")]
    public async Task IneligibleRoomsOrStreamsStopAtMetadata(string original, string replacement)
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue(Play.Replace(original, replacement));
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.StreamVoiceAsync(321, (_, _) => throw new InvalidOperationException(), default));
        Assert.Equal("当前直播间没有可用的语音流。", error.Message);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task InvalidOrCancelledRequestsDoNotStartNetworkActivity()
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.StreamVoiceAsync(0, (_, _) => Task.CompletedTask, default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.StreamVoiceAsync(1, null!, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.StreamVoiceAsync(1, (_, _) => Task.CompletedTask, new CancellationToken(true)));
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task SignedQueryIsNotIncludedInMetadataFailure()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue((req, _) =>
        {
            Assert.NotNull(req.RequestUri);
            throw new HttpRequestException(req.RequestUri.AbsoluteUri);
        });
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.StreamVoiceAsync(321, (_, _) => Task.CompletedTask, default));
        Assert.Equal("未能获取直播间语音信息，请检查网络。", error.Message);
        Assert.Null(error.InnerException);
    }

    [Fact]
    public async Task AccountChangeDuringLookupDoesNotOpenMedia()
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        handler.Queue(Navigation);
        RequestGate gate = handler.PauseNext(Play);
        Task request = client.StreamVoiceAsync(321, (_, _) => Task.CompletedTask, default);
        await gate.WaitForRequestAsync();
        client.ClearSession();
        gate.Resume();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() => request);
        Assert.Equal(-101, error.Code);
        Assert.Equal(2, handler.RequestCount);
    }

    [WithFfmpeg]
    public async Task SendsSignedAudioRequestAndDecodesOfflineFlvWithoutForwardingCookies()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue((req, _) =>
        {
            Assert.NotNull(req.RequestUri);
            Assert.Equal("https://api.live.bilibili.com/xlive/web-room/v2/index/getRoomPlayInfo",
                req.RequestUri.GetLeftPart(UriPartial.Path));
            Assert.Contains("SESSDATA=test-session", req.Headers.GetValues("Cookie").Single());
            Assert.Matches(
                @"^\?codec=0&format=0&only_audio=1&platform=web&protocol=0&qn=80&room_id=321"
                    + @"&supported_drms=0&web_location=444\.8&wts=[0-9]+&w_rid=[0-9a-f]{32}$",
                req.RequestUri.Query);
            return Task.FromResult(ApiHandler.Reply(Play));
        });
        handler.Queue((req, _) =>
        {
            Assert.Equal("one.bilivideo.com", req.RequestUri?.Host);
            Assert.False(req.Headers.Contains("Cookie"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)
            { Headers = { Location = new Uri("https://wrong.example/track.flv") } });
        });
        handler.Queue((req, _) =>
        {
            Assert.Equal("two.bilivideo.cn", req.RequestUri?.Host);
            Assert.False(req.Headers.Contains("Cookie"));
            Assert.Equal("https://live.bilibili.com/321", req.Headers.Referrer?.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(EmptyFlv()) });
        });
        using BilibiliClient client = handler.SignedIn();
        using MemoryStream pcm = new();
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(10));
        await client.StreamVoiceAsync(321, (input, token) => input.CopyToAsync(pcm, token), deadline.Token);
        Assert.Equal(32_000, pcm.Length);
        Assert.Equal(new byte[32_000], pcm.ToArray());
        Assert.Equal(4, handler.RequestCount);
    }

    [WithFfmpeg]
    public async Task ExplicitDecoderCanDecodeOfflineFlv()
    {
        string path = Assert.IsType<string>(FfmpegLocator.Find());
        FfmpegDecoder decoder = new(path);
        using MemoryStream input = new(EmptyFlv());
        using MemoryStream output = new();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        await decoder.RunAsync(input, (pcm, ct) => pcm.CopyToAsync(output, ct), timeout.Token);
        Assert.Equal(32000, output.Length);
    }

    [Fact]
    public async Task InvalidManualChoiceStopsBeforeOpeningTheLiveStream()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue(Play);
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.StreamVoiceAsync(321, (_, _) => Task.CompletedTask, default, "ffmpeg.cmd"));
        Assert.Contains("选择 ffmpeg.exe", error.Message);
        Assert.Equal(2, handler.RequestCount);
    }

    [WithFfmpeg]
    public async Task MediaConnectionErrorsDoNotLeakSignedAddresses()
    {
        ApiHandler handler = new();
        handler.Queue(Navigation);
        handler.Queue(Play);
        handler.Queue((req, _) =>
        {
            Assert.NotNull(req.RequestUri);
            throw new HttpRequestException(req.RequestUri.AbsoluteUri);
        });
        handler.Queue((_, _) => throw new TaskCanceledException("do-not-log"));
        using BilibiliClient client = handler.SignedIn();
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.StreamVoiceAsync(321, (_, _) => Task.CompletedTask, default));
        Assert.Equal("直播间语音连接失败，请稍后重试。", error.Message);
        Assert.Null(error.InnerException);
        Assert.Equal(4, handler.RequestCount);
    }

    [WithFfmpeg]
    public async Task InvalidFlvReportsSafeDecodeFailure()
    {
        using MemoryStream input = new(new byte[32]);
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(10));
        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            new FfmpegDecoder().RunAsync(input, (stream, ct) => stream.CopyToAsync(Stream.Null, ct), deadline.Token));
        Assert.Equal("无法解码直播间语音，请确认直播间正在播出。", error.Message);
        Assert.Null(error.InnerException);
    }

    [WithFfmpeg]
    public async Task ModelFailurePropagatesWhileClosingDecoder()
    {
        using MemoryStream input = new(EmptyFlv());
        InvalidOperationException expected = new("模型加载失败");
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new FfmpegDecoder().RunAsync(input, (_, _) => throw expected, default));
        Assert.Same(expected, error);
    }

    [WithFfmpeg]
    public async Task CancellationInterruptsDecoderAndReader()
    {
        using MemoryStream input = new(EmptyFlv());
        using CancellationTokenSource cancel = new(TimeSpan.FromSeconds(10));
        RequestGate reader = new();
        Task decoding = new FfmpegDecoder().RunAsync(input, async (_, token) =>
        {
            await reader.PauseAsync(token);
            token.ThrowIfCancellationRequested();
        }, cancel.Token);
        await reader.WaitForRequestAsync();
        await cancel.CancelAsync();
        reader.Resume();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => decoding);
    }

    // One offline FLV tag with one second of zero-filled mono 44.1 kHz PCM.
    private static byte[] EmptyFlv()
    {
        const int bytes = 44_100 * 2;
        byte[] header = [70, 76, 86, 1, 4, 0, 0, 0, 9, 0, 0, 0, 0, 8, 1, 0x58, 0x89, 0, 0, 0, 0, 0, 0, 0, 0x3e];
        byte[] flv = new byte[header.Length + bytes + 4];
        header.CopyTo(flv, 0);
        BinaryPrimitives.WriteInt32BigEndian(flv.AsSpan(^4), 11 + 1 + bytes);
        return flv;
    }
}
