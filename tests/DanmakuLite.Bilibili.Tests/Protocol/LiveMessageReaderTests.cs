using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Protocol;

public sealed class LiveMessageReaderTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static List<LiveMessage> Read(object command)
    {
        List<LiveMessage> messages = new();
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(command), Now, messages.Add);
        return messages;
    }

    [Theory]
    [InlineData("用***", 7, false, "用***")]
    [InlineData("显示...", 7, false, "显示名")]
    [InlineData("显示...", 7, true, "显示...")]
    [InlineData("显示…", 8, false, "显示…")]
    [InlineData("", 7, false, "显示名")]
    [InlineData("", 7, true, "")]
    [InlineData("", 8, false, "")]
    public void NestedChatPreservesMaskedNamesAndOnlyFallsBackToThePublicSender(
        string name, int profileId, bool mystery, string expected)
    {
        object[] meta = new object[16];
        meta[4] = 1_799_999_998;
        meta[13] = new { emoticon_unique = "sample" };
        meta[15] = new { user = new { uid = profileId, @base = new { name = "显示名", is_mystery = mystery } } };
        var packet = new
        {
            cmd = "DANMU_MSG:3:7",
            msg_id = "345",
            info = new object[] { meta, "赞", new object[] { 7, name } }
        };
        Assert.Equal(new LiveMessage(MessageKind.Chat, expected, "[赞]", Now.AddSeconds(-2), "chat-345", UserId: 7)
        { IsAnonymous = mystery, Event = LiveEventKind.EmoticonChat },
            Assert.Single(Read(new { msg = packet })));
    }

    [Theory]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(96)]
    [InlineData(97)]
    [InlineData(512)]
    public void LongNamesSurviveChatGiftsAndInteractionFields(int length)
    {
        string name = new('海', length);
        var data = new { uid = 7, uname = name, num = 1, giftName = "花", msg_type = 1 };
        object[] chat = [Array.Empty<int>(), "晚安", new object[] { 7, name }];
        Assert.Equal(name, Assert.Single(Read(new { cmd = "DANMU_MSG", info = chat })).Nickname);
        foreach (string cmd in new[] { "ENTRY_EFFECT", "INTERACT_WORD", "SEND_GIFT", "ROOM_BLOCK_MSG" })
        {
            Assert.Equal(name, Assert.Single(Read(new { cmd, data })).Nickname);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(512, true)]
    [InlineData(513, false)]
    public void EmptyOrOversizeChatIsIgnoredAndClockSkewIsClamped(int length, bool accepted)
    {
        string body = new('字', length);
        List<LiveMessage> messages = Read(new
        {
            cmd = "DANMU_MSG",
            info = new object[] { new[] { 0, 0, 0, 0, long.MaxValue }, body }
        });
        if (accepted)
        {
            Assert.Equal(new LiveMessage(MessageKind.Chat, "", body, Now), Assert.Single(messages));
        }
        else
        {
            Assert.Empty(messages);
        }
    }

    [Fact]
    public void GiftWireVersionsShareAnOpaqueTransactionIdAndPreserveAllBatchItems()
    {
        // Fixed wire sample so changes to protobuf tag numbers cannot change the fixture in lockstep.
        byte[] bytes = Convert.FromHexString(
            "08071203E794B2"
            + "521C1203E88AB1180228AC4D4204676F6C644A047469643150FFA3A7DA06"
            + "521D1203E6989F18032864420673696C7665724A047469643250FEA3A7DA06");
        List<LiveMessage> batch = Read(new { cmd = "SEND_GIFT_V2", data = new { pb = Convert.ToBase64String(bytes) } });
        var data = new
        {
            giftName = "花",
            uid = 7,
            uname = "甲",
            num = 2,
            price = 9900,
            timestamp = 1799999999,
            tid = "tid1",
            coin_type = "gold"
        };
        LiveMessage direct = Assert.Single(Read(new { cmd = "SEND_GIFT", data }));
        Assert.NotNull(direct.Id);
        Assert.DoesNotContain("tid1", direct.Id);
        Assert.Equal(new LiveMessage(MessageKind.Gift, "甲", "花", Now.AddSeconds(-1), direct.Id, 2, 19.8m, 7), direct);
        Assert.Collection(batch, first => Assert.Equal(direct, first), second =>
        {
            Assert.NotNull(second.Id);
            Assert.NotEqual(direct.Id, second.Id);
            Assert.Equal(new LiveMessage(MessageKind.Gift, "甲", "星", Now.AddSeconds(-2), second.Id, 3, 0, 7), second);
        });
        Assert.Empty(Read(new { cmd = "COMBO_SEND", data }));
    }

    [Fact]
    public void GiftUsesStaticArtFromGiftInfoInsteadOfAvatarOrBlindBox()
    {
        var data = new
        {
            giftName = "花",
            num = 1,
            face = "https://i0.hdslb.com/avatar.jpg",
            blind_gift = new { original_gift_name = "惊喜盲盒", img_basic = "https://i0.hdslb.com/box.png" },
            gift_info = new
            {
                img_basic = "http://i0.hdslb.com/flower.png?token=test",
                webp = "//i0.hdslb.com/flower.webp?token=test",
                gif = "//i0.hdslb.com/flower.gif"
            }
        };
        LiveMessage gift = Assert.Single(Read(new { cmd = "SEND_GIFT", data }));
        Assert.Equal("https://i0.hdslb.com/flower.png", gift.GiftIconUrl);
        Assert.Equal("https://i0.hdslb.com/flower.webp", gift.GiftAnimationUrl);
        Assert.Equal("惊喜盲盒", gift.BoxName);

        var malformed = data with
        {
            gift_info = new { img_basic = "https://invalid.test/x", webp = "http://invalid.test/x.webp", gif = "" }
        };
        LiveMessage fallback = Assert.Single(Read(new { cmd = "SEND_GIFT", data = malformed }));
        Assert.Equal(gift with { GiftIconUrl = null, GiftAnimationUrl = null }, fallback);
    }

    [Theory]
    [InlineData("//i0.hdslb.com/image.webp", "", "https://i0.hdslb.com/image.webp")]
    [InlineData("//i0.hdslb.com/image.GIF", "", "https://i0.hdslb.com/image.GIF")]
    [InlineData("", "//i0.hdslb.com/image.webp", "https://i0.hdslb.com/image.webp")]
    public void AStandaloneAnimatedGiftAlsoProvidesTheStaticCover(string basic, string webp, string expected)
    {
        var data = new { giftName = "礼物", num = 1, gift_info = new { img_basic = basic, webp } };
        LiveMessage gift = Assert.Single(Read(new { cmd = "SEND_GIFT", data }));
        Assert.Equal(expected, gift.GiftAnimationUrl);
        Assert.Equal(expected, gift.GiftIconUrl);
    }

    [Fact]
    public void EachBatchRewardHasItsOwnValidatedGiftImageOrFallback()
    {
        // gift_item[10].gift_info[35] 中的静态图[1]与动图[5]，第二件礼物仅动图地址有效。
        byte[] bytes = Convert.FromHexString(
            "52201203E88AB118019A02160A142F2F69302E6864736C622E636F6D2F312E706E67"
            + "523C1203E6989F18019A02320A1A68747470733A2F2F696E76616C69642E746573742F32"
            + "2E706E672A142F2F69302E6864736C622E636F6D2F322E676966"
            + "52201203E69C8818019A02160A142F2F696E76616C69642E746573742F332E706E67");
        List<LiveMessage> gifts = Read(new { cmd = "SEND_GIFT_V2", data = new { pb = Convert.ToBase64String(bytes) } });
        Assert.Equal(["花", "星", "月"], gifts.Select(gift => gift.Text));
        Assert.Equal(["https://i0.hdslb.com/1.png", "https://i0.hdslb.com/2.gif", null],
            gifts.Select(gift => gift.GiftIconUrl));
        Assert.Equal([null, "https://i0.hdslb.com/2.gif", null], gifts.Select(gift => gift.GiftAnimationUrl));
    }

    [Fact]
    public void GiftSnapshotCarriesItsOwnWebPAlongsideTheStillImage()
    {
        // gift_item[10].gift_info[35].webp[2]
        byte[] bytes = Convert.FromHexString(
            "52371203E88AB118019A022D0A142F2F69302E6864736C622E636F6D2F312E706E67"
            + "12152F2F69302E6864736C622E636F6D2F312E77656270");
        var data = new { pb = Convert.ToBase64String(bytes) };
        LiveMessage gift = Assert.Single(Read(new { cmd = "SEND_GIFT_V2", data }));
        Assert.Equal("https://i0.hdslb.com/1.png", gift.GiftIconUrl);
        Assert.Equal("https://i0.hdslb.com/1.webp", gift.GiftAnimationUrl);
    }

    [Fact]
    public void BlindBoxBatchKeepsEachRewardValueAndDeduplicatesItsJsonDelivery()
    {
        // Broadcast field 9 is shared by both rewards (field 10). Their total_coin differs from their value.
        byte[] bytes = Convert.FromHexString(
            "08071203E794B24A111A0CE6838AE5969CE79BB2E79B92308827"
            + "52191203E88AB1180228AC4D3888274204676F6C644A0474696431"
            + "52181203E6989F180328643888274204676F6C644A0474696432");
        List<LiveMessage> batch = Read(new { cmd = "SEND_GIFT_V2", data = new { pb = Convert.ToBase64String(bytes) } });
        var data = new
        {
            giftName = "花",
            uid = 7,
            uname = "甲",
            num = 2,
            price = 9900,
            total_coin = 5000,
            coin_type = "gold",
            tid = "tid1",
            blind_gift = new { original_gift_name = "惊喜盲盒", original_gift_price = "5000", gift_tip_price = 1 }
        };
        LiveMessage direct = Assert.Single(Read(new { cmd = "SEND_GIFT", data }));
        Assert.Equal(direct, batch[0]);
        Assert.All(batch, gift =>
        {
            Assert.Equal("惊喜盲盒", gift.BoxName);
            Assert.Equal(5m, gift.BoxUnitPrice);
        });
        MessageTimeline timeline = new();
        timeline.Accept(direct);
        foreach (LiveMessage gift in batch)
        {
            timeline.Accept(gift);
        }

        Assert.Equal([19.8m, 0.3m], timeline.Read().Select(line => line.Message.Price));
    }

    [Fact]
    public void MissingGiftPriceUsesTipPriceAndNeverUsesTheBoxCost()
    {
        var data = new
        {
            giftName = "花",
            num = 3,
            coin_type = "gold",
            total_coin = 15000,
            blind_gift = new { original_gift_name = "惊喜盲盒", gift_tip_price = "1250" }
        };
        LiveMessage gift = Assert.Single(Read(new { cmd = "SEND_GIFT", data }));
        Assert.Equal(3.75m, gift.Price);
        Assert.Equal("惊喜盲盒", gift.BoxName);
        Assert.Null(gift.BoxUnitPrice);
    }

    [Theory]
    [InlineData("silver", 100, "盲盒", 5000, "盲盒")]
    [InlineData("gold", 0, "盲盒", -1, "盲盒")]
    [InlineData("gold", 0, " ", 5000, null)]
    public void IncompleteOrFreeRewardsKeepTheGiftWithoutInventingPrices(
        string coinType, int price, string name, int boxPrice, string? expectedName)
    {
        var data = new
        {
            giftName = "星",
            num = 2,
            coin_type = coinType,
            price,
            total_coin = 10000,
            blind_gift = new { original_gift_name = name, original_gift_price = boxPrice }
        };
        LiveMessage gift = Assert.Single(Read(new { cmd = "SEND_GIFT", data }));
        Assert.Equal(new LiveMessage(MessageKind.Gift, "", "星", Now, Count: 2) { BoxName = expectedName }, gift);
    }

    [Fact]
    public void InvalidGiftFieldsAreIgnoredWithoutDroppingOtherEvents()
    {
        Assert.Empty(Read(new { cmd = "SEND_GIFT_V2", data = new { pb = "invalid base64" } }));
        Assert.Empty(Read(new { cmd = "SEND_GIFT_V2", data = new { pb = "Uv8=" } }));
        Assert.Empty(Read(new { cmd = "SEND_GIFT", data = new { giftName = "花", num = 0 } }));
        Assert.Empty(Read(new { cmd = "SEND_GIFT", data = new { giftName = "", num = 3 } }));
        Assert.Empty(Read(new { cmd = "SEND_GIFT", data = new { giftName = "花", num = long.MaxValue } }));
        var item = new { gift_name = "应援棒", num = "3", coin_type = "silver", price = 100 };
        Assert.Equal(new LiveMessage(MessageKind.Gift, "", "应援棒", Now, Count: 3),
            Assert.Single(Read(new { cmd = "SEND_GIFT", data = item })));
    }

    [Fact]
    public void SuperChatAndBatchRecallShareExactLargeIdsAndIgnoreDuplicateTranslation()
    {
        var data = new
        {
            id = 25633924938475009L,
            message = "留言",
            price = 30,
            start_time = 1799999999,
            uid = 83,
            user_info = new { uname = "乙" }
        };
        LiveMessage message = Assert.Single(Read(new { cmd = "SUPER_CHAT_MESSAGE", data }));
        Assert.Equal(new LiveMessage(MessageKind.SuperChat, "乙", "留言", Now.AddSeconds(-1),
            "sc-25633924938475009", Price: 30, UserId: 83), message);
        Assert.Empty(Read(new { cmd = "SUPER_CHAT_MESSAGE_JPN", data }));
        object[] ids = new object[] { "25633924938475009", 932, -1, "malformed" };
        List<LiveMessage> removed = Read(new { cmd = "SUPER_CHAT_MESSAGE_DELETE", data = new { ids } });
        Assert.Collection(removed,
            first => Assert.Equal(new LiveMessage(MessageKind.SuperChatDelete, "", "", Now, message.Id), first),
            second => Assert.Equal(new LiveMessage(MessageKind.SuperChatDelete, "", "", Now, "sc-932"), second));
    }
}
