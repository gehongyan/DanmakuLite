using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Protocol;

public sealed class FanMedalTests
{
    private static LiveMessage Read(object packet)
    {
        List<LiveMessage> messages = new();
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(packet), DateTimeOffset.UnixEpoch, messages.Add);
        return Assert.Single(messages);
    }

    private static FanMedal? ReadProto(string cmd, string hex)
    {
        string pb = Convert.ToBase64String(Convert.FromHexString(hex));
        return Read(new { cmd, data = new { pb } }).Medal;
    }

    private static LiveMessage Chat(object? user, object? badge = null)
    {
        object[] meta = new object[16];
        meta[15] = new { user };
        object?[] info = [meta, "你好", new object[] { 7, "用***" }, badge, 0, 0, 0, 1];
        return Read(new { cmd = "DANMU_MSG", info });
    }

    [Fact]
    public void WornMedalPreservesCssColorsAndRankWithoutExposingOtherProfileFields()
    {
        var medal = new
        {
            level = 42,
            name = " 歌友 ",
            guard_level = 2,
            guard_icon = "//i0.hdslb.com/icon.png?discard=1",
            v2_medal_color_start = "#A773F199",
            v2_medal_color_end = "#1177FF99",
            v2_medal_color_border = "#A775EE",
            v2_medal_color_text = "#FFFFFF",
            v2_medal_color_level = "#A773F1E6",
            ruid = 12345678
        };
        LiveMessage chat = Chat(new { uid = 7, medal }, new object[] { 3, "旧牌" });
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
        MessageTimeline room = new();
        LiveMessage chat = Chat(null) with { Medal = new FanMedal("小花", 20, 3) };
        room.Accept(chat with { Medal = new FanMedal("歌友", 27, 3, first) });
        room.Accept(chat);
        room.Accept(chat with { Medal = new FanMedal("小花", 20, 2) });
        room.Accept(chat with { Medal = new FanMedal("歌友", 28, 3, second) });
        room.Accept(chat);
        Assert.Equal(
            [first, first, null, second, second],
            room.Read().Select(entry => Assert.IsType<FanMedal>(entry.Message.Medal).GuardIcon));
        MessageTimeline otherRoom = new();
        otherRoom.Accept(chat);
        FanMedal medal = Assert.IsType<FanMedal>(Assert.Single(otherRoom.Read()).Message.Medal);
        Assert.Null(medal.GuardIcon);
    }

    [Fact]
    public void MissingOrNullRankCanUseTheSameLegacyMedalWithoutLosingModernStyle()
    {
        object[] badge = new object[] { "24", "歌友", "", 0, 0, "", 0, 0, 0, 0, "3", 1, "123" };
        var medal = new
        {
            name = "歌友",
            level = 24,
            ruid = 123,
            guard_icon = "//i0.hdslb.com/guard.png",
            v2_medal_color_start = "#1177FF99"
        };
        FanMedal expected = new("歌友", 24, 3, "https://i0.hdslb.com/guard.png", "#1177FF99");
        Assert.Equal(expected, Chat(new { medal, guard = new { level = 2 } }, badge).Medal);
        var missing = new
        {
            medal.name,
            medal.level,
            medal.guard_icon,
            medal.v2_medal_color_start,
            guard_level = (int?)null
        };
        Assert.Equal(expected, Chat(new { medal = missing }, badge[..11]).Medal);
    }

    [Fact]
    public void RoomRankAndOtherMedalsCannotOverrideAnExplicitOrUnrelatedRank()
    {
        object[] badge = new object[] { 24, "歌友", "", 0, 0, "", 0, 0, 0, 0, 3, 1, 123 };
        var medal = new { name = "歌友", level = 24, ruid = 123, guard_level = (int?)null };
        int Rank(object worn)
        {
            LiveMessage message = Chat(new { medal = worn, guard = new { level = 1 } }, badge);
            Assert.NotNull(message.Medal);
            return message.Medal.GuardLevel;
        }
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
        object[] badge = new object[] { "24", "歌友", "", 0, 0, "", 0, 0x010203, 0x11BBCC, 0x66DDEE, 3 };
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
            name = "歌友",
            level = "20",
            guard_level = 3,
            guard_icon = "https://i0.hdslb.com.invalid/a",
            color_start = 0x010203,
            color_end = 0x1000000,
            color_border = -1,
            v2_medal_color_start = "url(https://example.com)",
            v2_medal_color_level = "#11223G"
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
        var medalInfo = new { medal_level = 15, medal_name = "小花", medal_color_start = 0xBBDDFF };
        var sender = new { medal = new { level = 16, name = "小花", guard_level = 2 } };
        var gift = new { giftName = "花", num = 1, medal_info = medalInfo, sender_uinfo = sender };
        var sc = new { id = 1, price = 30, message = "你好", medal_info = medalInfo, uinfo = sender };
        FanMedal modern = new("小花", 16, 2);
        Assert.Equal(modern, Read(new { cmd = "SEND_GIFT", data = gift }).Medal);
        Assert.Equal(modern, Read(new { cmd = "SUPER_CHAT_MESSAGE", data = sc }).Medal);
        Assert.Equal(new FanMedal("小花", 15, ColorStart: "#BBDDFF"),
            Read(new { cmd = "SUPER_CHAT_MESSAGE", data = new { sc.id, sc.price, sc.message, medal_info = medalInfo } })
                .Medal);
    }

    [Fact]
    public void ProtobufGiftsPreferSenderMedalToTheLegacyBadge()
    {
        // 固定消息字节，独立检查两种礼物牌子的 protobuf 字段编号。
        const string legacy = "420F28183203E6AD8C407F480850096003";
        const string gift = "52071203E88AB11802";
        const string sender = "7A161A140A03E6AD8C101958027A09234137373346313939";
        Assert.Equal(new FanMedal("歌", 24, 3, ColorStart: "#00007F", ColorEnd: "#000008",
            ColorBorder: "#000009"), ReadProto("SEND_GIFT_V2", legacy + gift));
        Assert.Equal(
            new FanMedal("歌", 25, 2, ColorStart: "#A773F199"),
            ReadProto("SEND_GIFT_V2", legacy + gift + sender));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void InteractionsUseTheSameMedalColorsAsGifts(int action)
    {
        // 互动的第 9 项是旧牌，第 22 项和礼物的第 15 项共用含五种 CSS 色值的用户资料。
        const string legacy = "4A0F101B1A03E6989F2801300238034803";
        const string sender = "4208071A3E0A03E6989F101B58037A09233131373746463939820109233232373746463939"
            + "8A010723313137374646920107234646464646469A010723323243434646";
        FanMedal expected = new("星", 27, 3, ColorStart: "#1177FF99", ColorEnd: "#2277FF99",
            ColorBorder: "#1177FF", ColorText: "#FFFFFF", ColorLevel: "#22CCFF");
        Assert.Equal(expected, ReadProto("SEND_GIFT_V2", "080752071203E88AB118027A" + sender));
        Assert.Equal(expected, ReadProto("INTERACT_WORD_V2", $"080728{action:X2}" + legacy + "B201" + sender));
        Assert.Equal(expected, ReadProto("INTERACT_WORD_V2", $"080728{action:X2}B201" + sender));
    }

    [Fact]
    public void InteractionsOnlySupplementMatchingMedalsWithValidColors()
    {
        const string entry = "080728014A0F101B1A03E6989F2801300238034803B201";
        FanMedal legacy = new("星", 27, 3, ColorStart: "#000001", ColorEnd: "#000002", ColorBorder: "#000003");
        FanMedal? Decode(string sender) => ReadProto("INTERACT_WORD_V2", entry + sender);
        // 仅起始色有效，结束色格式错误，边框色缺失。
        Assert.Equal(legacy with { ColorStart = "#1177FF99" },
            Decode("2408071A200A03E6989F101B58037A0923313137374646393982010923494E56414C494421"));
        Assert.Equal(legacy, Decode("1808081A140A03E6989F101B58037A09233131373746463939")); // 其他用户
        Assert.Equal(legacy, Decode("1808071A140A03E6AD8C101B58037A09233131373746463939")); // 其他牌名
        Assert.Equal(legacy, Decode("1808071A140A03E6989F101C58037A09233131373746463939")); // 等级不同
        Assert.Null(Decode("1C0807120220011A140A03E6989F101B58037A09233131373746463939")); // 神秘人
        Assert.Null(Decode("1C08074A0208011A140A03E6989F101B58037A09233131373746463939")); // 匿名
    }
}
