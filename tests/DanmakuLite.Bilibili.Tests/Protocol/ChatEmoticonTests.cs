using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Protocol;

public sealed class ChatEmoticonTests
{
    private const string Picture = "https://i0.hdslb.com/bfs/live/hi.png";

    private static LiveMessage Read(string body, object? emote = null, object? extra = null)
    {
        object?[] metadata = new object?[16];
        metadata[13] = emote;
        metadata[15] = new { extra };
        JsonElement packet = JsonSerializer.SerializeToElement(new
        {
            cmd = "DANMU_MSG:4:0",
            info = new object[] { metadata, body, new object[] { 123, "观众" } }
        });
        List<LiveMessage> messages = new();
        LiveMessageReader.Read(packet, DateTimeOffset.UnixEpoch, messages.Add);
        return Assert.Single(messages);
    }

    [Theory]
    [InlineData("你好")]
    [InlineData("[你好]")]
    public void StandaloneEmoteRetainsTheBracketedFallbackAndOriginalCdnPath(string body)
    {
        LiveMessage message = Read(body, new
        {
            emoticon_unique = "room_1",
            url = "http://i0.hdslb.com/bfs/live/hi.png"
        });
        Assert.Equal("[你好]", message.Text);
        Assert.NotNull(message.Emoticons);
        Assert.Equal(new ChatEmoticon(message.Text, Picture), Assert.Single(message.Emoticons));
    }

    [Fact]
    public void LegacyPictureWithoutAnIdentifierUsesTheOriginalTextAsItsLabel()
    {
        LiveMessage message = Read("你好", new { url = Picture });
        Assert.NotNull(message.Emoticons);
        Assert.Equal(new ChatEmoticon("你好", Picture), Assert.Single(message.Emoticons));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedTextRetainsOnlyReferencedShortcodesWithTrustedPictures(bool stringExtra)
    {
        const string text = "谢谢[你好][谢谢][你好]！[加油][甲][乙]";
        var extra = new
        {
            emots = new Dictionary<string, object>
            {
                ["[你好]"] = new { url = Picture },
                ["[谢谢]"] = new { url = "//i1.biliimg.com/thanks.gif?from=live" },
                ["[加油]"] = new { url = "https://invalid.example/bad.png" },
                ["[未使用]"] = new { url = Picture },
                ["谢谢"] = new { url = Picture },
                ["[甲][乙]"] = new { url = Picture }
            }
        };
        LiveMessage message = Read(text, extra: stringExtra ? JsonSerializer.Serialize(extra) : extra);
        Assert.Equal(text, message.Text);
        Assert.NotNull(message.Emoticons);
        Assert.Equal([new ChatEmoticon("[你好]", Picture),
            new ChatEmoticon("[谢谢]", "https://i1.biliimg.com/thanks.gif")], message.Emoticons);
    }

    [Theory]
    [InlineData("file:///C:/Windows/file.png")]
    [InlineData("https://i0.hdslb.com.example.org/bad.png")]
    [InlineData("https://user@i1.biliimg.com/bad.png")]
    [InlineData("https://i1.biliimg.com:8443/bad.png")]
    public void InvalidAddressFallsBackToText(string url)
    {
        LiveMessage message = Read("比心", new { emoticon_unique = "upower_1", url });
        Assert.Equal("[比心]", message.Text);
        Assert.Null(message.Emoticons);
    }

    [Fact]
    public void CorruptAndOversizedExtraFieldsDoNotDiscardTheMessage()
    {
        string extra = """{"emots":{"[你好]":{"url":"https://i0.hdslb.com/bfs/live/hi.png"}}}""";
        foreach (string invalid in new[] { "{", "null", """{"emots":false}""", extra.PadRight(65537) })
        {
            LiveMessage message = Read("[你好]", extra: invalid);
            Assert.Equal("[你好]", message.Text);
            Assert.Null(message.Emoticons);
        }
    }

    [Fact]
    public void AMessageCannotQueueAnUnlimitedNumberOfDistinctPictures()
    {
        var emots = Enumerable.Range(0, 30).ToDictionary(i => $"[{i}]", i => new { url = $"{Picture}/{i}" });
        string text = string.Concat(emots.Keys);
        LiveMessage message = Read(text, extra: new { emots });
        Assert.Equal(text, message.Text);
        Assert.NotNull(message.Emoticons);
        Assert.Equal(16, message.Emoticons.Count);
    }
}
