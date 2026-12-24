using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Protocol;

public sealed class FanMedalTests
{
    private static LiveMessage Read(object packet)
    {
        var messages = new List<LiveMessage>();
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(packet), DateTimeOffset.UnixEpoch, messages.Add);
        return Assert.Single(messages);
    }

    private static LiveMessage Chat(object? user, object? badge = null)
    {
        var meta = new object[16];
        meta[15] = new { user };
        object?[] info = [meta, "你好", new object[] { 7, "用***" }, badge, 0, 0, 0, 1];
        return Read(new { cmd = "DANMU_MSG", info });
    }

    [Fact]
    public void WornMedalPreservesCssColorsAndRankWithoutExposingOtherProfileFields()
    {
        var medal = new
        {
            level = 42, name = " 歌友 ", guard_level = 2, guard_icon = "//i0.hdslb.com/icon.png?discard=1",
            v2_medal_color_start = "#A773F199", v2_medal_color_end = "#1177FF99",
            v2_medal_color_border = "#A775EE", v2_medal_color_text = "#FFFFFF",
            v2_medal_color_level = "#A773F1E6", ruid = 12345678
        };
        var chat = Chat(new { uid = 7, medal }, new object[] { 3, "旧牌" });
        Assert.Equal("用***", chat.Nickname);
        Assert.Equal(new FanMedal("歌友", 42, 2, "https://i0.hdslb.com/icon.png",
            "#A773F199", "#1177FF99", "#A775EE", "#FFFFFF", "#A773F1E6"), chat.Medal);
        Assert.DoesNotContain("12345678", JsonSerializer.Serialize(chat.Medal));
    }

    [Fact]
    public void MissingIconsReuseOnlyTheLatestIconOfTheSameRoomAndRank()
    {
        const string first = "https://i0.hdslb.com/first.png";
        const string second = "https://i0.hdslb.com/second.png";
        var room = new MessageTimeline();
        var chat = Chat(null) with { Medal = new FanMedal("小花", 20, 3) };
        room.Accept(chat with { Medal = new FanMedal("歌友", 27, 3, first) });
        room.Accept(chat);
        room.Accept(chat with { Medal = new FanMedal("小花", 20, 2) });
        room.Accept(chat with { Medal = new FanMedal("歌友", 28, 3, second) });
        room.Accept(chat);
        Assert.Equal([first, first, null, second, second], room.Read().Select(e => e.Message.Medal!.GuardIcon));
        var otherRoom = new MessageTimeline();
        otherRoom.Accept(chat);
        Assert.Null(Assert.Single(otherRoom.Read()).Message.Medal!.GuardIcon);
    }

    [Fact]
    public void MissingOrNullRankCanUseTheSameLegacyMedalWithoutLosingModernStyle()
    {
        var badge = new object[] { "24", "歌友", "", 0, 0, "", 0, 0, 0, 0, "3", 1, "123" };
        var medal = new { name = "歌友", level = 24, ruid = 123, guard_icon = "//i0.hdslb.com/guard.png",
            v2_medal_color_start = "#1177FF99" };
        var expected = new FanMedal("歌友", 24, 3, "https://i0.hdslb.com/guard.png", "#1177FF99");
        Assert.Equal(expected, Chat(new { medal, guard = new { level = 2 } }, badge).Medal);
        var missing = new { medal.name, medal.level, medal.guard_icon, medal.v2_medal_color_start, guard_level = (int?)null };
        Assert.Equal(expected, Chat(new { medal = missing }, badge[..11]).Medal);
    }

    [Fact]
    public void RoomRankAndOtherMedalsCannotOverrideAnExplicitOrUnrelatedRank()
    {
        var badge = new object[] { 24, "歌友", "", 0, 0, "", 0, 0, 0, 0, 3, 1, 123 };
        var medal = new { name = "歌友", level = 24, ruid = 123, guard_level = (int?)null };
        int Rank(object worn) => Chat(new { medal = worn, guard = new { level = 1 } }, badge).Medal!.GuardLevel;
        Assert.Equal(0, Rank(medal with { guard_level = 0 }));
        Assert.Equal(2, Rank(medal with { guard_level = 2 }));
        Assert.Equal(0, Rank(medal with { ruid = 124 }));
        Assert.Equal(0, Rank(medal with { name = "新牌" }));
        Assert.Equal(0, Rank(medal with { level = 25 }));
        badge[10] = 4;
        Assert.Equal(0, Rank(medal));
    }

    [Fact]
    public void LegacyArrayUsesNumericGradientAndNeverInheritsTheRoomRank()
    {
        var badge = new object[] { "24", "歌友", "", 0, 0, "", 0, 0x010203, 0x11BBCC, 0x66DDEE, 3 };
        Assert.Equal(new FanMedal("歌友", 24, 3, ColorStart: "#11BBCC", ColorEnd: "#66DDEE",
            ColorBorder: "#010203"), Chat(null, badge).Medal);
        Assert.Equal(new FanMedal("歌友", 7, ColorStart: "#011223"),
            Chat(null, new object[] { 7, "歌友", "", 0, 0x011223 }).Medal);
    }

    [Fact]
    public void BadgesFromAnonymousOrUnrelatedProfilesAreIgnored()
    {
        var medal = new { level = 30, name = "歌友" };
        Assert.Null(Chat(new { uid = 8, medal }).Medal);
        Assert.Null(Chat(new { uid = 7, medal, anon = new { } }).Medal);
        Assert.Null(Chat(new { uid = 7, medal, @base = new { is_mystery = true } },
            new object[] { 12, "歌友" }).Medal);
    }

    [Fact]
    public void InvalidStylesDoNotDiscardTheBadgeOrTheChat()
    {
        var medal = new
        {
            name = "歌友", level = "20", guard_level = 3, guard_icon = "https://i0.hdslb.com.invalid/a",
            color_start = 0x010203, color_end = 0x1000000, color_border = -1,
            v2_medal_color_start = "url(https://example.com)", v2_medal_color_level = "#11223G"
        };
        Assert.Equal(new FanMedal("歌友", 20, 3, ColorStart: "#010203"), Chat(new { medal }).Medal);
        Assert.Null(Chat(null, new object[] { long.MaxValue, "勋章" }).Medal);
        Assert.Null(Chat(null, new object[] { 1, " " }).Medal);
        Assert.Null(Chat(null, new object[] { 0, "歌友" }).Medal);
        Assert.Null(Chat(null, Array.Empty<object>()).Medal);
    }

    [Fact]
    public void GiftAndSuperChatUseTheirSenderAndMedalInfoFields()
    {
        var medal_info = new { medal_level = 15, medal_name = "小花", medal_color_start = 0xBBDDFF };
        var sender = new { medal = new { level = 16, name = "小花", guard_level = 2 } };
        var gift = new { giftName = "花", num = 1, medal_info, sender_uinfo = sender };
        var sc = new { id = 1, price = 30, message = "你好", medal_info, uinfo = sender };
        var modern = new FanMedal("小花", 16, 2);
        Assert.Equal(modern, Read(new { cmd = "SEND_GIFT", data = gift }).Medal);
        Assert.Equal(modern, Read(new { cmd = "SUPER_CHAT_MESSAGE", data = sc }).Medal);
        Assert.Equal(new FanMedal("小花", 15, ColorStart: "#BBDDFF"),
            Read(new { cmd = "SUPER_CHAT_MESSAGE", data = new { sc.id, sc.price, sc.message, medal_info } }).Medal);
    }

    [Fact]
    public void ProtobufGiftsPreferSenderMedalToTheLegacyBadge()
    {
        // 固定消息字节，独立检查两种礼物牌子的 protobuf 字段编号。
        const string legacy = "420F28183203E6AD8C407F480850096003";
        const string gift = "52071203E88AB11802";
        const string sender = "7A161A140A03E6AD8C101958027A09234137373346313939";
        static FanMedal? Decode(string hex)
        {
            var pb = Convert.ToBase64String(Convert.FromHexString(hex));
            return Read(new { cmd = "SEND_GIFT_V2", data = new { pb } }).Medal;
        }
        Assert.Equal(new FanMedal("歌", 24, 3, ColorStart: "#00007F", ColorEnd: "#000008",
            ColorBorder: "#000009"), Decode(legacy + gift));
        Assert.Equal(new FanMedal("歌", 25, 2, ColorStart: "#A773F199"), Decode(legacy + gift + sender));
    }
}
