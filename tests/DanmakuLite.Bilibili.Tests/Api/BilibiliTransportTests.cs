using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Authentication;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class BilibiliTransportTests
{
    [Theory]
    [InlineData("/relative/path")]
    [InlineData("https://user@api.bilibili.com/test")]
    [InlineData("https://api.bilibili.com:4433/test")]
    [InlineData("http://api.live.bilibili.com/room")]
    [InlineData("https://api.bilibili.com.example.invalid/test")]
    [InlineData("https://live-trace.bilibili.com/other")]
    public async Task UnexpectedDestinationsAreRejectedBeforeSending(string url)
    {
        ApiHandler handler = new();
        using BilibiliTransport transport = new(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            transport.RequestAsync(new LoginSession(), url, CancellationToken.None));

        Assert.Equal(0, handler.RequestCount);
    }
}
