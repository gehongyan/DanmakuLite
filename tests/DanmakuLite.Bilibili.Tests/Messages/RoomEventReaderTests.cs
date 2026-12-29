using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Bilibili.Messages.Events;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class RoomEventReaderTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static List<LiveMessage> Read(string command, object packet)
    {
        List<LiveMessage> messages = new();
        RoomEventReader.Read(command, JsonSerializer.SerializeToElement(packet), Now, messages.Add);
        return messages;
    }

    [Fact]
    public void ComposedNoticesPreserveEachLongPublicNameAndThePrivateSummary()
    {
        string[] names = [new('海', 220), new('风', 220), new('舟', 220)];
        var data = new { id = 11, award_users = names.Select(uname => new { uname }) };
        LiveMessage award = Assert.Single(Read("ANCHOR_LOT_AWARD", new { data }));
        Assert.Equal($"天选开奖 · {string.Join("、", names)}中奖", award.Text);
        Assert.Equal("天选开奖 · 3 人中奖", award.TextWithoutNames);
        LiveMessage packet = Assert.Single(Read("POPULARITY_RED_POCKET_WINNER_LIST",
            new { data = new { winner_info = new[] { new object[] { 7, names[0] } } } }));
        Assert.Equal($"红包开奖 · {names[0]}中奖", packet.Text);
        LiveMessage battle = Assert.Single(Read("PK_BATTLE_PRE", new { data = new { uname = names[0] } }));
        Assert.Equal($"PK 即将开始 · {names[0]}", battle.Text);
    }

    [Fact]
    public void LotteryPhasesHaveDifferentKeysAndResultNamesAreBounded()
    {
        LiveMessage start = Assert.Single(Read("ANCHOR_LOT_START",
            new { data = new { id = 11, award_name = "签名照", award_num = 2, danmu = "抽奖" } }));
        LiveMessage end = Assert.Single(Read("ANCHOR_LOT_END", new { data = new { id = 11 } }));
        string[] winners = ["小花", "甲", "乙", "丙"];
        LiveMessage result = Assert.Single(Read("ANCHOR_LOT_AWARD",
            new
            {
                data = new
                {
                    id = 11,
                    award_name = "签名照",
                    award_users = winners.Select(uname => new { uname })
                }
            }));

        Assert.Equal(LiveEventKind.LotteryStart, start.Event);
        Assert.Contains("签名照", start.Text);
        Assert.Contains("抽奖", start.Text);
        Assert.Equal(LiveEventKind.LotteryAward, end.Event);
        Assert.Equal(LiveEventKind.LotteryAward, result.Event);
        Assert.Contains("小花", result.Text);
        Assert.Contains("4 人", result.Text);
        Assert.Contains("4 人中奖", result.TextWithoutNames);
        Assert.DoesNotContain("小花", result.TextWithoutNames);
        Assert.DoesNotContain("丙", result.Text);
        Assert.Equal(3, new[] { start.Id, end.Id, result.Id }.OfType<string>().Distinct().Count());
    }

    [Fact]
    public void RedPacketVersionsShareKeysWithoutMergingStartAndAwards()
    {
        var data = new { lot_id = 19, sender_name = "甲", rp_type = 2 };
        LiveMessage start = Assert.Single(Read("POPULARITY_RED_POCKET_V2_START", new { data }));
        var winner = new
        {
            data = new { lot_id = "19", total_num = 1, winner_info = new object[] { new object[] { 101, "乙", 0, 0 } } }
        };
        LiveMessage award = Assert.Single(Read("POPULARITY_RED_POCKET_V2_WINNER_LIST", winner));

        Assert.Equal("甲", start.Nickname);
        Assert.Equal(LiveEventKind.RedPacketStart, start.Event);
        Assert.Equal(LiveEventKind.RedPacketAward, award.Event);
        Assert.Contains("乙", award.Text);
        Assert.Equal("红包开奖 · 1 人中奖", award.TextWithoutNames);
        Assert.NotNull(start.Id);
        Assert.NotEqual(start.Id, award.Id);
        Assert.Equal(start.Id, Assert.Single(Read("POPULARITY_RED_POCKET_START", new { data })).Id);
        Assert.Equal(award.Id, Assert.Single(Read("POPULARITY_RED_POCKET_WINNER_LIST", winner)).Id);
    }

    [Fact]
    public void ActivityAttributionUsesOnlyTheSender()
    {
        var sender = new { uid = 15, @base = new { name = "小春" }, wealth = new { level = 24 } };
        LiveMessage effect = Assert.Single(Read("EFFECT_DANMAKU_MSG",
            new { data = new { sender_uinfo = sender, text = "烟花", uid = 19 } }));
        Assert.Equal(15, effect.UserId);
        Assert.Equal(24, effect.WealthLevel);
        Assert.Equal("小春", effect.Nickname);
        foreach (string command in new[] { "POPULARITY_RED_POCKET_START", "POPULARITY_RED_POCKET_V2_START" })
        {
            LiveMessage start = Assert.Single(Read(command,
                new { data = new { lot_id = 9, sender_uid = "15", sender_name = "小春", uid = 19 } }));
            Assert.Equal(15, start.UserId);
        }
        LiveMessage lottery = Assert.Single(Read("ANCHOR_LOT_START",
            new { data = new { id = 7, sender_uid = 15, award_name = "明信片" } }));
        Assert.Equal(15, lottery.UserId);
        LiveMessage result = Assert.Single(Read("ANCHOR_LOT_AWARD",
            new { data = new { id = 7, uid = 15, award_users = new[] { new { uid = 15, uname = "小春" } } } }));
        Assert.Equal(0, result.UserId);
        LiveMessage admin = Assert.Single(Read("room_admin_entrance", new { uid = 15, uname = "小春" }));
        Assert.Equal(0, admin.UserId);
        Assert.Equal(0, Assert.Single(Read("ANCHOR_LOT_START",
            new { data = new { id = 7, room_id = 15, uid = 15 } })).UserId);
    }

    [Fact]
    public void MysteryUsersAndMalformedFieldsCannotLeakIntoAnAnnouncement()
    {
        LiveMessage sender = Assert.Single(Read("POPULARITY_RED_POCKET_V2_START",
            new
            {
                data = new { lot_id = 4, sender_uid = 15, sender_name = "不公开", is_mystery = true, wealth_level = 25 }
            }));
        Assert.DoesNotContain("不公开", sender.Nickname);
        Assert.True(sender.IsAnonymous);
        Assert.Equal(0, sender.WealthLevel);
        LiveMessage effect = Assert.Single(Read("EFFECT_DANMAKU_MSG", new
        {
            data = new
            {
                goods_info = new { text = "烟花" },
                sender_uinfo = new
                {
                    anon = new { },
                    @base = new { name = "不公开" }
                }
            }
        }));
        Assert.Empty(effect.Nickname);
        Assert.True(effect.IsAnonymous);
        Assert.Empty(Read("ROOM_ADMINS", new { uids = new object[] { new { } } }));
        Assert.Empty(Read("COMMON_NOTICE_DANMAKU", new
        {
            data = new { content_segments = new[] { new { text = new string('花', 513) } } }
        }));
        Assert.Empty(Read("NOTICE_MSG", new { msg_common = "文本\0" }));
        Assert.Empty(Read("LIVE", Array.Empty<int>()));
        Assert.Single(Read("LIVE", new { }));
        Assert.Single(Read("PREPARING", new { }));
    }

    [Fact]
    public void ReadableNoticeSegmentsSkipImagesUrlsAndHighlightDelimiters()
    {
        object[] segments =
        [
            new { type = 1, text = "恭喜<%小花%>" },
            new { type = 2, img_url = "unused" },
            new { type = 1 },
            new { type = 3, text = "晋级", uri = "unused" }
        ];
        LiveMessage notice = Assert.Single(Read("COMMON_NOTICE_DANMAKU", new
        {
            data = new { content_segments = segments }
        }));
        Assert.Equal("恭喜小花晋级", notice.Text);
        Assert.Equal(LiveEventKind.Notice, notice.Event);
        Assert.Equal("欢迎", Assert.Single(Read("NOTICE_MSG", new { msg_self = "<%欢迎%>", msg_common = "欢迎，点击查看" })).Text);
        Assert.Empty(Read("COMMON_NOTICE_DANMAKU", new
        {
            data = new { content_segments = new[] { new { type = 2 } } }
        }));
    }

    [Fact]
    public void EffectKeepsOnlyPublicTextAndDoesNotEchoItsAnimationConfig()
    {
        var data = new
        {
            goods_info = new { action = "投喂", name = "烟花", num = "x1", text = "新年好" },
            sender_uinfo = new { @base = new { name = "甲" } }
        };
        LiveMessage effect = Assert.Single(Read("EFFECT_DANMAKU_MSG", new { data }));
        Assert.Equal(LiveEventKind.Effect, effect.Event);
        Assert.Equal("甲", effect.Nickname);
        Assert.Contains("烟花", effect.Text);
        Assert.Contains("新年好", effect.Text);
        Assert.Empty(Read("DANMU_ACTIVITY_CONFIG", new
        {
            data = new { mock_options = new[] { new { dm_extra = "新年好" } } }
        }));
        Assert.Equal("新年活动", Assert.Single(Read("DANMU_ACTIVITY_CONFIG", new { data = new { title = "新年活动" } })).Text);
    }

    [Theory]
    [InlineData("LIVE", LiveEventKind.LiveStart)]
    [InlineData("PREPARING", LiveEventKind.LiveEnd)]
    [InlineData("WARNING", LiveEventKind.Warning)]
    [InlineData("CUT_OFF", LiveEventKind.CutOff)]
    [InlineData("ROOM_BLOCK_MSG", LiveEventKind.Block)]
    [InlineData("ROOM_SILENT_ON", LiveEventKind.SilentOn)]
    [InlineData("ROOM_SILENT_OFF", LiveEventKind.SilentOff)]
    [InlineData("ROOM_ADMINS", LiveEventKind.AdminList)]
    [InlineData("room_admin_entrance", LiveEventKind.AdminAdd)]
    [InlineData("ROOM_ADMIN_REVOKE", LiveEventKind.AdminRemove)]
    public void RoomEventsMapToDistinctDisplayOptions(string command, LiveEventKind kind)
    {
        var packet = new { roomid = 1, msg = "系统提示", uids = new[] { 12, 13 }, data = new { uid = 99, uname = "小花" } };
        LiveMessage message = Assert.Single(Read(command, packet));
        Assert.Equal(MessageKind.Interaction, message.Kind);
        Assert.Equal(kind, message.Event);
        Assert.NotEmpty(message.Text);
        Assert.Equal(Now, message.SentAt);
    }

    [Fact]
    public void RoomChangeAndModerationRetainRelevantDetails()
    {
        LiveMessage change = Assert.Single(Read("ROOM_CHANGE", new { data = new { title = "夜聊", area_name = "聊天" } }));
        Assert.Equal(LiveEventKind.RoomChange, change.Event);
        Assert.Equal("夜聊", change.RoomTitle);
        Assert.Equal("聊天", change.RoomArea);
        LiveMessage area = Assert.Single(Read("ROOM_CHANGE", new
        {
            data = new { title = " ", parent_area_name = "音乐" }
        }));
        Assert.Null(area.RoomTitle);
        Assert.Equal("音乐", area.RoomArea);
        LiveMessage title = Assert.Single(Read("ROOM_CHANGE", new { data = new { title = "点歌时间" } }));
        Assert.Equal("点歌时间", title.RoomTitle);
        Assert.Null(title.RoomArea);
        MessageTimeline history = new();
        history.SetVisibleEvents([LiveEventKind.RoomChange]);
        long revision = history.Revision;
        history.Accept(change);
        Assert.Empty(history.Read());
        Assert.Equal(revision, history.Revision);
        LiveMessage block = Assert.Single(Read("ROOM_BLOCK_MSG", new
        {
            data = new { uname = "甲", vaild_period = "2小时有效" }
        }));
        Assert.Equal("甲", block.Nickname);
        Assert.Contains("2小时", block.Text);
        Assert.Contains("平台原因", Assert.Single(Read("CUT_OFF", new { msg = "平台原因" })).Text);
        Assert.Empty(Read("ROOM_CHANGE", new { data = new { area_id = 1 } }));
    }

    [Fact]
    public void BattleAliasesDeduplicateByStageAndDoNotEmitRepeatedScoreTicks()
    {
        var packet = new
        {
            pk_id = "22",
            data = new { init_info = new { votes = 34 }, match_info = new { votes = 12 } }
        };
        LiveMessage begin = Assert.Single(Read("PK_BATTLE_START_NEW", packet));
        LiveMessage end = Assert.Single(Read("PK_BATTLE_END", packet));
        Assert.Equal(LiveEventKind.Battle, begin.Event);
        Assert.Equal(begin.Id, Assert.Single(Read("PK_BATTLE_START", packet)).Id);
        Assert.Equal(end.Id, Assert.Single(Read("PK_BATTLE_SETTLE_V2", packet)).Id);
        Assert.NotEqual(begin.Id, end.Id);
        Assert.Contains("34", end.Text);
        Assert.Contains("12", end.Text);
        Assert.Empty(Read("PK_BATTLE_PROCESS_NEW", packet));
    }
}
