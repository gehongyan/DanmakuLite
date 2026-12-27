using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;

namespace DanmakuLite.Bilibili.Tests.Authentication;

public sealed class WbiTests
{
    private const long Timestamp = 1702204169;

    // Public example from bilibili-API-collect, docs/misc/sign/wbi.
    private static readonly JsonElement Profile = JsonSerializer.Deserialize<JsonElement>("""
        {"wbi_img":{
            "img_url":"https://i0.hdslb.com/bfs/wbi/7cd084941338484aae1ad9425b84077c.png",
            "sub_url":"https://i0.hdslb.com/bfs/wbi/4932caff0ff746eab6f01bf08b70ac45.png"
        }}
        """);
    private static readonly Wbi Signer = new(Profile, new MessageClock(Timestamp));

    [Fact]
    public void SignSortsTimestampWithParametersAndMatchesReference()
    {
        string query = Signer.Sign(("zab", "1919810"), ("foo", "114"), ("bar", "514"));
        Assert.Equal("bar=514&foo=114&wts=1702204169&zab=1919810&w_rid=8f6f2b5b3d485fe1886cec6a0be8c5d4", query);
    }

    [Fact]
    public void SignFiltersSpecialCharactersAndEncodesUtf8BeforeSigning()
    {
        string query = Signer.Sign(("tag name", "弹幕 !'()*+&=%"));
        Assert.Equal(
            "tag%20name=%E5%BC%B9%E5%B9%95%20%2B%26%3D%25&wts=1702204169&w_rid=cfef17bdc13dc25e346ae7f12cb77740",
            query);
    }

    [Fact]
    public void SignReplacesOldSignatureAndTimestamp()
    {
        string query = Signer.Sign(("wts", "123"), ("w_rid", "stale"), ("web_location", "444.8"));
        Assert.Equal("web_location=444.8&wts=1702204169&w_rid=9de195e072460108c4828dd3a3ccfb8d", query);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(599, true)]
    [InlineData(600, false)]
    public void KeyCanBeReusedForTenMinutes(int seconds, bool expected)
    {
        MessageClock clock = new(Timestamp);
        Wbi signer = new(Profile, clock);
        clock.Advance(TimeSpan.FromSeconds(seconds));
        Assert.Equal(expected, signer.IsFresh());
    }

    [Fact]
    public void ReusedSignerReadsTheCurrentTimeForEachRequest()
    {
        MessageClock clock = new(Timestamp);
        Wbi signer = new(Profile, clock);
        clock.Advance(TimeSpan.FromSeconds(12));
        string query = signer.Sign(out long timestamp, ("web_location", "444.8"));
        Assert.Equal(Timestamp + 12, timestamp);
        Assert.Contains($"wts={timestamp}&", query);
    }
}
