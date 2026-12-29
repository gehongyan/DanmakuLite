using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Protocol;

public sealed class SenderInfoTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static LiveMessage Read(object packet)
    {
        List<LiveMessage> messages = new();
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(packet), Now, messages.Add);
        return Assert.Single(messages);
    }

    private static LiveMessage Chat(object? user, object? legacy = null, string cmd = "DANMU_MSG", long uid = 7)
    {
        object[] meta = new object[16];
        meta[15] = new { user };
        object[] info = new object[17];
        info[0] = meta;
        info[1] = "你好";
        info[2] = new object[] { uid, "甲***" };
        info[3] = new object[] { 12, "星" };
        info[4] = new[] { 33 };
        info[16] = new[] { legacy };
        return Read(new { cmd, info });
    }

    [Theory]
    [InlineData("DANMU_MSG")]
    [InlineData("DANMU_MSG_MIRROR")]
    public void WealthIsIndependentOfUserLevelMedalAndGuard(string command)
    {
        var user = new { uid = "7", wealth = new { level = "24" }, guard = new { level = 1 } };
        LiveMessage line = Chat(user, 17, command);
        Assert.Equal(24, line.WealthLevel);
        Assert.False(line.IsAnonymous);
        Assert.Equal(12, line.Medal?.Level);
        Assert.Equal("甲***", line.Nickname);
        Assert.Equal(17, Chat(null, "17", command).WealthLevel);
        Assert.Equal(0, Chat(null, null, command).WealthLevel);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-8)]
    [InlineData(long.MaxValue)]
    [InlineData("24.5")]
    public void InvalidLevelDoesNotFallBackToConflictingDataOrDropChat(object level)
    {
        LiveMessage line = Chat(new { uid = 7, wealth = new { level } }, 17);
        Assert.Equal(0, line.WealthLevel);
        Assert.Equal("你好", line.Text);
    }

    [Fact]
    public void AnonymousAndUnrelatedUsersNeverSupplyTheWealthBadge()
    {
        var user = new { uid = 7, wealth = new { level = 24 } };
        Assert.Equal(0, Chat(user with { uid = 8 }, 17).WealthLevel);
        Assert.Equal(0, Chat(user, 17, uid: 0).WealthLevel);
        foreach (object hidden in new object[]
        {
            new { user.uid, user.wealth, anon = new { } },
            new { user.uid, user.wealth, @base = new { is_mystery = 1 } }
        })
        {
            LiveMessage line = Chat(hidden, 17);
            Assert.True(line.IsAnonymous);
            Assert.Equal(0, line.WealthLevel);
            Assert.Null(line.Medal);
        }
    }

    [Fact]
    public void GiftSuperChatAndRedPacketUseThePublicSenderNameWithoutUsingTheReceiver()
    {
        const string shortName = "远方的...";
        const string full = "远方的灯火亮起来了";
        var sender = new { uid = 7, @base = new { name = full } };
        var data = new
        {
            uid = 7,
            uname = shortName,
            sender_uid = 7,
            sender_name = shortName,
            sender_uinfo = sender,
            receiver_uinfo = new { uid = 8, @base = new { name = "远方的收礼人" } },
            uinfo = sender,
            user_info = new { uname = shortName, is_mystery = false },
            is_mystery = false,
            num = 1,
            giftName = "礼物",
            price = 30,
            message = "加油",
            id = 42
        };
        foreach (string cmd in new[] { "SEND_GIFT", "SUPER_CHAT_MESSAGE", "POPULARITY_RED_POCKET_START" })
        {
            Assert.Equal(full, Read(new { cmd, data }).Nickname);
            LiveMessage masked = Read(new { cmd, data = data with { is_mystery = true } });
            Assert.True(masked.IsAnonymous);
            Assert.Equal(cmd == "POPULARITY_RED_POCKET_START" ? "神秘人" : shortName, masked.Nickname);
        }

        LiveMessage hidden = Read(new
        {
            cmd = "SUPER_CHAT_MESSAGE",
            data = data with { user_info = data.user_info with { is_mystery = true } }
        });
        Assert.True(hidden.IsAnonymous);
        Assert.Equal(shortName, hidden.Nickname);
    }

    [Fact]
    public void GiftAndGuardUseOnlyTheSenderAndLegacyGiftSupportsWealthLevel()
    {
        var sender = new { uid = 7, wealth = new { level = 24 } };
        var receiver = new { uid = 8, wealth = new { level = 51 } };
        var gift = new { uid = 7, uname = "甲", num = 1, giftName = "礼物", wealth_level = 17, receiver_uinfo = receiver };
        Assert.Equal(17, Read(new { cmd = "SEND_GIFT", data = gift }).WealthLevel);
        var data = new
        {
            gift.uid,
            gift.num,
            gift.giftName,
            guard_level = 3,
            sender_uinfo = sender,
            receiver_uinfo = receiver
        };
        Assert.Equal(24, Read(new { cmd = "SEND_GIFT", data }).WealthLevel);
        Assert.Equal(24, Read(new { cmd = "USER_TOAST_MSG_V2", data }).WealthLevel);
        Assert.Equal(0, Read(new { cmd = "SEND_GIFT", data = data with { sender_uinfo = receiver } }).WealthLevel);
    }

    [Theory]
    [InlineData("INTERACT_WORD")]
    [InlineData("SUPER_CHAT_MESSAGE")]
    [InlineData("LIKE_INFO_V3_CLICK")]
    [InlineData("USER_VIRTUAL_MVP")]
    public void UserActionsReadTheSendingProfileAndRespectMysteryFlag(string cmd)
    {
        var data = new
        {
            uid = 7,
            uname = "甲",
            msg_type = 2,
            id = 11,
            price = 30,
            message = "留言",
            goods_name = "虚拟道具",
            user_info = new { uname = "甲", user_level = 33 },
            is_mystery = false,
            uinfo = new { uid = 7, wealth = new { level = 24 } }
        };
        Assert.Equal(24, Read(new { cmd, data }).WealthLevel);
        LiveMessage line = Read(new { cmd, data = data with { is_mystery = true } });
        Assert.True(line.IsAnonymous);
        Assert.Equal(0, line.WealthLevel);
    }

    [Fact]
    public void RequiredEntryEffectUsesTheOrdinaryEffectIdAndOnlyTheEntrantsLevel()
    {
        var data = new
        {
            uid = 7,
            timestamp = 1799999999,
            copy_writing = "欢迎 <%甲%>",
            wealthy_info = new
            {
                uid = 0,
                level = 24
            }
        };
        LiveMessage normal = Read(new { cmd = "ENTRY_EFFECT", data });
        LiveMessage required = Read(new { cmd = "ENTRY_EFFECT_MUST_RECEIVE", data });
        Assert.NotNull(normal.Id);
        Assert.Equal(normal, required);
        Assert.Equal(7, required.UserId);
        Assert.Equal(24, required.WealthLevel);
        Assert.Equal(LiveEventKind.EntryEffect, required.Event);
        var mismatch = data with { wealthy_info = new { uid = 8, level = 31 } };
        Assert.Equal(0, Read(new { cmd = "ENTRY_EFFECT", data = mismatch }).WealthLevel);
    }

    [Theory]
    [InlineData("INTERACT_WORD_V2")]
    [InlineData("SEND_GIFT_V2")]
    [InlineData("ONLINE_RANK_V3")]
    public void ProtobufShortNamesUseOnlyTheMatchingPublicProfile(string cmd)
    {
        // 展示名为 Sail...，用户资料中的 base.name 为 Sailing。
        string ReadName(byte profileId, bool anonymous)
        {
            string profile = $"08{profileId:X2}12090A075361696C696E67" + (anonymous ? "4A00" : "");
            string field = $"{profile.Length / 2:X2}{profile}";
            string row = cmd switch
            {
                "INTERACT_WORD_V2" => "080712075361696C2E2E2E2801B201" + field,
                "SEND_GIFT_V2" => "080712075361696C2E2E2E52071203E88AB118027A" + field,
                _ => "080722075361696C2E2E2E280142" + field
            };
            if (cmd == "ONLINE_RANK_V3")
            {
                row = $"1A{row.Length / 2:X2}{row}";
            }
            string pb = Convert.ToBase64String(Convert.FromHexString(row));
            LiveMessage message = Read(new { cmd, data = new { pb } });
            return message.Kind == MessageKind.Statistic ? message.Text : message.Nickname;
        }

        Assert.Equal("Sailing", ReadName(7, false));
        Assert.Equal("Sail...", ReadName(8, false));
        Assert.Equal(cmd == "ONLINE_RANK_V3" ? "神秘人" : "Sail...", ReadName(7, true));
    }

    [Theory]
    [InlineData("INTERACT_WORD_V2", "08072802B201")]
    [InlineData("SEND_GIFT_V2", "080752071203E88AB118027A")]
    public void ProtobufSenderFieldsAreSharedByGiftAndInteraction(string cmd, string prefix)
    {
        // 外层分别为 uinfo(22) 和 sender_uinfo(15)，内部 wealth(4).level(1)。
        LiveMessage Decode(string suffix)
        {
            string pb = Convert.ToBase64String(Convert.FromHexString(prefix + suffix));
            return Read(new { cmd, data = new { pb } });
        }
        Assert.Equal(24, Decode("06080722020818").WealthLevel);
        Assert.Equal(0, Decode("06080822020818").WealthLevel);
        foreach (string suffix in new[] { "0A08071202200122020818", "0A0807220208184A020801" })
        {
            LiveMessage line = Decode(suffix);
            Assert.True(line.IsAnonymous);
            Assert.Equal(0, line.WealthLevel);
        }
    }
}
