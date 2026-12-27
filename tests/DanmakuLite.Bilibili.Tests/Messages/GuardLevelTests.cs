using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class GuardLevelTests
{
    private static LiveMessage Read(object packet)
    {
        List<LiveMessage> messages = new();
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(packet), DateTimeOffset.UnixEpoch, messages.Add);
        return Assert.Single(messages);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EntryEffectsUseTheCurrentRoomRankEvenWithAnUnrelatedMedal(int level)
    {
        var user = new { uid = 7, guard = new { level }, medal = new { name = "星", level = 20, guard_level = 3 } };
        LiveMessage entry = Read(new
        {
            cmd = "ENTRY_EFFECT",
            data = new { uid = 7, uinfo = user, privilege_type = 3 }
        });
        Assert.Equal(LiveEventKind.GuardEntry, entry.Event);
        Assert.Equal(level, entry.GuardLevel);
        Assert.Equal(3, entry.Medal?.GuardLevel);

        LiveMessage required = Read(new
        {
            cmd = "ENTRY_EFFECT_MUST_RECEIVE",
            data = new { uid = 7, privilege_type = level }
        });
        Assert.Equal(LiveEventKind.GuardEntry, required.Event);
        Assert.Equal(level, required.GuardLevel);
        LiveMessage legacy = Read(new { cmd = "ENTRY_EFFECT", data = new { uid = 7, guard_level = level } });
        Assert.Equal(LiveEventKind.GuardEntry, legacy.Event);
        Assert.Equal(level, legacy.GuardLevel);

        object[] info = new object[8];
        info[1] = "你好";
        info[2] = new object[] { 7, "甲" };
        info[7] = level;
        LiveMessage chat = Read(new { cmd = "DANMU_MSG", info });
        Assert.Equal(LiveEventKind.GuardChat, chat.Event);
        Assert.Equal(level, chat.GuardLevel);
    }

    [Fact]
    public void HiddenUnrelatedAndInvalidRanksDoNotCreateGuardEntries()
    {
        var medal = new { name = "星", level = 20, guard_level = 3 };
        foreach (object data in new object[]
        {
            new { uid = 7, uinfo = new { uid = 7, medal } },
            new { uid = 7, uinfo = new { uid = 8, guard = new { level = 3 } } },
            new { uid = 7, is_mystery = true, guard_level = 3 },
            new { uid = 7, uinfo = new { uid = 7, guard = new { level = 0 } }, privilege_type = 3 },
            new { uid = 7, guard_level = 4 }
        })
        {
            LiveMessage entry = Read(new { cmd = "ENTRY_EFFECT", data });
            Assert.Equal(LiveEventKind.EntryEffect, entry.Event);
            Assert.Equal(0, entry.GuardLevel);
        }
    }
}
