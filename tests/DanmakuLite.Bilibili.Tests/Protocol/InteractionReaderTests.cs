using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Protocol;

public sealed class InteractionReaderTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static List<LiveMessage> Read(string cmd, object data, string? msgId = null)
    {
        List<LiveMessage> result = new();
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(new { cmd, data, msg_id = msgId }), Now, result.Add);
        return result;
    }

    [Theory]
    [InlineData(1, LiveEventKind.Enter, "进入了直播间")]
    [InlineData(2, LiveEventKind.Follow, "关注了主播")]
    [InlineData(3, LiveEventKind.Share, "分享了直播间")]
    [InlineData(4, LiveEventKind.Follow, "特别关注了主播")]
    [InlineData(5, LiveEventKind.Follow, "与主播互相关注")]
    public void InteractionTypesShareTheSameIdentityAcrossWireFormats(int type, LiveEventKind kind, string text)
    {
        var data = new { uid = "7", uname = "甲", msg_type = type, timestamp = 1799999999 };
        LiveMessage first = Assert.Single(Read("INTERACT_WORD", data));
        Assert.NotNull(first.Id);
        Assert.Equal(new LiveMessage(MessageKind.Interaction, "甲", text, Now.AddSeconds(-1), first.Id, UserId: 7)
        { Event = kind }, first);
        // 固定线上的字段号。第 5 项是动作，第 7 项是 Unix 秒。
        byte[] bytes = Convert.FromHexString($"08071203E794B228{type:X2}38FFA3A7DA06");
        var v2 = new { pb = Convert.ToBase64String(bytes) };
        Assert.Equal(first, Assert.Single(Read("INTERACT_WORD_V2", v2)));
        Assert.Equal(first, Assert.Single(Read("INTERACT_WORD_V2", data)));
    }

    [Fact]
    public void ProtobufInteractionCarriesTheWornMedalAndSkipsUnrelatedFields()
    {
        byte[] bytes = Convert.FromHexString("08071203E794B222010128024A0910051A03E6989F4803");
        LiveMessage message = Assert.Single(Read("INTERACT_WORD_V2", new { pb = Convert.ToBase64String(bytes) }));
        Assert.Equal(new FanMedal("星", 5, 3), message.Medal);
        Assert.Equal(LiveEventKind.Follow, message.Event);
    }

    [Fact]
    public void GuardProtocolsUseSenderAndDeduplicateTheSamePurchaseWithoutDisclosingPaymentId()
    {
        var v2 = new
        {
            sender_uinfo = new { uid = 7, @base = new { name = "甲" } },
            receiver_uinfo = new { uid = 8, @base = new { name = "主播" } },
            guard_info = new { guard_level = 3, start_time = 1799999999 },
            pay_info = new { num = 3, unit = "月", payflow_id = "secret" },
            toast_msg = "<%甲%> 续费了舰长"
        };
        LiveMessage current = Assert.Single(Read("USER_TOAST_MSG_V2", v2));
        Assert.NotNull(current.Id);
        Assert.DoesNotContain("secret", current.Id);
        Assert.Equal(new LiveMessage(MessageKind.Interaction, "甲", "续费了舰长 · 3 个月", Now.AddSeconds(-1),
            current.Id, 3, UserId: 7)
        { Event = LiveEventKind.GuardRenew }, current);
        var legacy = new
        {
            uid = 7,
            username = "甲",
            role_name = "舰长",
            start_time = 1799999999,
            num = "3",
            unit = "月",
            v2.toast_msg
        };
        Assert.Equal(current, Assert.Single(Read("USER_TOAST_MSG", legacy)));
        LiveMessage gift = Assert.Single(Read("GUARD_BUY", new
        {
            uid = 7,
            username = "甲",
            guard_level = 3,
            start_time = 1799999999,
            num = 3
        }));
        Assert.Equal(current.Id, gift.Id);
        Assert.Equal(LiveEventKind.Guard, gift.Event);
        MessageTimeline timeline = new();
        timeline.Accept(gift);
        timeline.Accept(current);
        timeline.Accept(gift);
        Assert.Equal(current, Assert.Single(timeline.Read()).Message);
    }

    [Fact]
    public void GuardRenewalIsNotInferredFromTheNameOrUndocumentedOpType()
    {
        LiveMessage item = Assert.Single(Read("USER_TOAST_MSG_V2", new
        {
            uid = 7,
            username = "我续费了",
            op_type = 2,
            guard_level = 1,
            toast_msg = "<%我续费了%> 开通了总督"
        }));
        Assert.Equal(LiveEventKind.Guard, item.Event);
        Assert.Equal("开通了总督", item.Text);
    }

    [Fact]
    public void EntryEffectsSeparateTheDisplayedNameAndKeepMasking()
    {
        var data = new
        {
            uid = 7,
            copy_writing = "欢迎 <%甲***%> 来了",
            uinfo = new
            {
                uid = 7,
                @base = new { name = "实名" }
            }
        };
        LiveMessage entry = Assert.Single(Read("ENTRY_EFFECT", data));
        Assert.Equal("甲***", entry.Nickname);
        Assert.Equal("进入了直播间", entry.Text);
        Assert.Equal(LiveEventKind.EntryEffect, entry.Event);
        LiveMessage masked = Assert.Single(Read("LIKE_INFO_V3_CLICK", new { uid = 7, is_mystery = true, data.uinfo }));
        Assert.Empty(masked.Nickname);
        Assert.Equal(LiveEventKind.Like, masked.Event);
        Assert.Equal(1, masked.Count);
    }

    [Fact]
    public void LikesWithNoIdentifierCanBeMergedAndMvpKeepsItsOwnAction()
    {
        LiveMessage click = Assert.Single(Read("LIKE_INFO_V3_CLICK", new { uid = "7", uname = "甲" }));
        Assert.Equal(new LiveMessage(MessageKind.Interaction, "甲", "为主播点赞", Now, UserId: 7)
        { Event = LiveEventKind.Like }, click);
        LiveMessage reward = Assert.Single(Read("USER_VIRTUAL_MVP",
            new { uid = 7, uname = "甲", action = "解锁", goods_name = "守护圣法师", goods_num = 2, order_id = 123456789 }));
        Assert.Equal(LiveEventKind.Mvp, reward.Event);
        Assert.NotNull(reward.Id);
        Assert.DoesNotContain("123456789", reward.Id);
        Assert.Equal("解锁了守护圣法师 × 2", reward.Text);
        Assert.Equal(2, reward.Count);
    }

    [Fact]
    public void NanosecondTimestampsAreNormalizedAndAnExplicitDisplayNameCannotBeUnmasked()
    {
        var data = new
        {
            uid = 7,
            uname = "甲***",
            msg_type = 2,
            trigger_time = "1799999999500000000",
            uinfo = new { uid = 7, @base = new { name = "真实姓名" } }
        };
        LiveMessage message = Assert.Single(Read("INTERACT_WORD_V2", data));
        Assert.Equal("甲***", message.Nickname);
        Assert.Equal(Now.AddMilliseconds(-500), message.SentAt);
        Assert.NotNull(message.Id);
    }

    [Fact]
    public void BrokenOrUnknownInteractionsDoNotBecomeFictitiousActivity()
    {
        Assert.Empty(Read("INTERACT_WORD", new { uid = 7, msg_type = 99 }));
        Assert.Empty(Read("INTERACT_WORD_V2", new { pb = "???" }));
        Assert.Empty(Read("INTERACT_WORD_V2", new { pb = "Ev8=" }));
        Assert.Empty(Read("INTERACT_WORD_V2", new { pb = new string('A', 131073) }));
        Assert.Empty(Read("USER_TOAST_MSG", new { username = "甲", guard_level = 3, num = -1 }));
        Assert.Empty(Read("GUARD_BUY", new { username = "甲", guard_level = 99 }));
        Assert.Empty(Read("LIKE_INFO_V3_CLICK", new { }));
        Assert.Empty(Read("ENTRY_EFFECT", new { id = 123 }));
        Assert.Empty(Read("USER_VIRTUAL_MVP", new { uname = "甲" }));
    }
}
