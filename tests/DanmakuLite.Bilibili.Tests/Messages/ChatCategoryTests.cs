using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class ChatCategoryTests
{
    private const string Picture = "https://i0.hdslb.com/bfs/live/hi.png";

    private static LiveMessage Read(string text, int guardLevel, object? emote = null, object? extra = null,
        string cmd = "DANMU_MSG")
    {
        object?[] metadata = new object?[16];
        metadata[13] = emote;
        metadata[15] = new { extra };
        object?[] info = new object?[8];
        info[0] = metadata;
        info[1] = text;
        info[2] = new object[] { 7, "观众" };
        info[7] = guardLevel;
        List<LiveMessage> messages = new();
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(new
        {
            cmd,
            info
        }), DateTimeOffset.UnixEpoch, messages.Add);
        return Assert.Single(messages);
    }

    [Fact]
    public void TextAndStandaloneEmoticonsCanBeFilteredSeparatelyForEachMembership()
    {
        MessageTimeline timeline = new();
        var sticker = new { emoticon_unique = "room_1", url = Picture };
        timeline.Accept(Read("你好", 0));
        timeline.Accept(Read("鼓掌", 0, sticker));
        timeline.Accept(Read("你好", 1));
        timeline.Accept(Read("鼓掌", 2, sticker));
        timeline.Accept(Read("鼓掌", 3, sticker, cmd: "DANMU_MSG_MIRROR:4:0"));

        LiveEventKind[] kinds = [LiveEventKind.Chat, LiveEventKind.EmoticonChat, LiveEventKind.GuardChat,
            LiveEventKind.GuardEmoticonChat, LiveEventKind.Mirror];
        Assert.Equal(kinds, timeline.Read(MessageKind.Chat).Select(row => Assert.NotNull(row.Message.Category)));
        foreach (LiveEventKind kind in kinds)
        {
            timeline.SetVisibleEvents([kind]);
            Assert.Equal(kind, Assert.Single(timeline.Read()).Message.Category);
        }
    }

    [Theory]
    [InlineData("[花]", 0, LiveEventKind.EmoticonChat)]
    [InlineData(" [花][赞]　[花] ", 3, LiveEventKind.GuardEmoticonChat)]
    [InlineData("好听[花]", 0, LiveEventKind.Chat)]
    [InlineData("[赞] 加油 [花]", 2, LiveEventKind.GuardChat)]
    [InlineData("[花][未知]", 1, LiveEventKind.GuardChat)]
    [InlineData("[未知]", 0, LiveEventKind.Chat)]
    [InlineData("🙂", 0, LiveEventKind.Chat)]
    public void OnlyKnownShortcodesAndWhitespaceCountAsInlineEmoticonChat(
        string text,
        int guardLevel,
        LiveEventKind expected)
    {
        Dictionary<string, object> emots = new()
        {
            ["[花]"] = new { url = Picture },
            ["[赞]"] = new { url = Picture }
        };
        LiveMessage message = Read(text, guardLevel, extra: JsonSerializer.Serialize(new { emots }));
        Assert.Equal(expected, message.Category);
        Assert.Equal(text.Trim(), message.Text);
    }

    [Fact]
    public void EitherTheStandaloneIdentifierOrALegacyPictureIdentifiesAnEmoticon()
    {
        LiveMessage fallback = Read("鼓掌", 3, new { emoticon_unique = "room_1" });
        Assert.Equal(LiveEventKind.GuardEmoticonChat, fallback.Category);
        Assert.Null(fallback.Emoticons);
        Assert.Equal("[鼓掌]", fallback.Text);
        Assert.Equal(LiveEventKind.EmoticonChat, Read("鼓掌", 0, new { url = Picture }).Category);
        Assert.Equal(LiveEventKind.Chat, Read("[鼓掌]", 0, new { emoticon_unique = "" }).Category);
    }
}
