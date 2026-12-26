using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Bilibili.Messages.Events;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class RoomEventStatisticsTests
{
    private static Dictionary<LiveEventKind, string> Read(string command, object data)
    {
        var values = new Dictionary<LiveEventKind, string>();
        RoomEventReader.Read(command, JsonSerializer.SerializeToElement(new { data }), DateTimeOffset.UnixEpoch, message =>
        {
            Assert.Equal(MessageKind.Statistic, message.Kind);
            Assert.Null(message.Id);
            values.Add(message.Event!.Value, message.Text);
        });
        return values;
    }

    [Fact]
    public void TextCountersArePreferredAndMissingOnlineIsNotInferredFromHighEnergy()
    {
        Assert.Equal("1.5万", Read("WATCHED_CHANGE", new { num = 15009, text_small = "1.5万" })[LiveEventKind.Watched]);
        Assert.Equal("0", Read("LIKE_INFO_V3_UPDATE", new { click_count = "0" })[LiveEventKind.LikeCount]);
        var counts = Read("ONLINE_RANK_COUNT", new { count = 50, online_count = 13000, online_count_text = "1.3万" });
        Assert.Equal("50", counts[LiveEventKind.HighEnergy]);
        Assert.Equal("1.3万", counts[LiveEventKind.Online]);
        Assert.Single(Read("ONLINE_RANK_COUNT", new { count = 50 }));
        Assert.Empty(Read("ONLINE_RANK_COUNT", new { count = -1, online_count = new { } }));
        Assert.Empty(Read("WATCHED_CHANGE", new { text_small = "无效数据" }));
    }

    [Theory]
    [InlineData("ROOM_REAL_TIME_MESSAGE_UPDATE")]
    [InlineData("ROOM_REAL_TIME_MESSAGE_UPDATE_V2")]
    public void FollowersAndClubAreIndependentSnapshots(string command)
    {
        var values = Read(command, new { fans = "900", fans_club = 32 });
        Assert.Equal("900", values[LiveEventKind.Followers]);
        Assert.Equal("32", values[LiveEventKind.FanClub]);
        Assert.Single(Read(command, new { fans = -1, fans_club = 0 }));
    }

    [Fact]
    public void RankListAndProtobufOnlyUseTheFirstPublicRank()
    {
        var online_list = new[] { new { rank = 2, uname = "B" }, new { rank = 1, uname = "A" } };
        Assert.Equal("A", Read("ONLINE_RANK_V2", new { online_list })[LiveEventKind.Rank]);
        Assert.Equal("A", Read("ONLINE_RANK_V2", new { list = online_list })[LiveEventKind.Rank]);
        // data.pb 中第 3 号字段是榜单条目，第 4、5 号字段分别是昵称和名次。
        var pb = Convert.ToBase64String(Convert.FromHexString("1A0522014228021A052201412801"));
        Assert.Equal("A", Read("ONLINE_RANK_V3", new { pb })[LiveEventKind.Rank]);
        var masked = Convert.ToBase64String(Convert.FromHexString("1A0722014128013801"));
        Assert.Equal("神秘人", Read("ONLINE_RANK_V3", new { pb = masked })[LiveEventKind.Rank]);
        Assert.Equal("神秘人", Read("ONLINE_RANK_V2", new { online_list = new[] { new { rank = 1, uname = "A", is_mystery = true } } })[LiveEventKind.Rank]);
        Assert.Empty(Read("ONLINE_RANK_V3", new { pb = "not base64" }));
        Assert.Empty(Read("ONLINE_RANK_V3", new { pb = "Gv8=" }));
        Assert.Empty(Read("ONLINE_RANK_V3", new { pb = new string('A', 140_000) }));
    }
}
