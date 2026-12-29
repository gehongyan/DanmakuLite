using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Bilibili.Messages.Events;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class RoomEventStatisticsTests
{
    private static Dictionary<LiveEventKind, string> Read(string command, object data)
    {
        Dictionary<LiveEventKind, string> values = new();
        RoomEventReader.Read(command, JsonSerializer.SerializeToElement(new
        {
            data
        }), DateTimeOffset.UnixEpoch, message =>
        {
            Assert.Equal(MessageKind.Statistic, message.Kind);
            Assert.Null(message.Id);
            values.Add(Assert.NotNull(message.Event), message.Text);
        });
        return values;
    }

    [Fact]
    public void TextCountersArePreferredAndMissingOnlineIsNotInferredFromHighEnergy()
    {
        Assert.Equal("1.5万", Read("WATCHED_CHANGE", new { num = 15009, text_small = "1.5万" })[LiveEventKind.Watched]);
        Assert.Equal("0", Read("LIKE_INFO_V3_UPDATE", new { click_count = "0" })[LiveEventKind.LikeCount]);
        Dictionary<LiveEventKind, string> counts = Read("ONLINE_RANK_COUNT", new
        {
            count = 50,
            online_count = 13000,
            online_count_text = "1.3万"
        });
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
        Dictionary<LiveEventKind, string> values = Read(command, new { fans = "900", fans_club = 32 });
        Assert.Equal("900", values[LiveEventKind.Followers]);
        Assert.Equal("32", values[LiveEventKind.FanClub]);
        Assert.Single(Read(command, new { fans = -1, fans_club = 0 }));
    }

    [Fact]
    public void RankListAndProtobufUseTheFirstPlaceAsTheCounter()
    {
        var onlineList = new[] { new { rank = 2, uname = "B" }, new { rank = 1, uname = "A" } };
        Assert.Equal("A", Read("ONLINE_RANK_V2", new { online_list = onlineList })[LiveEventKind.Rank]);
        Assert.Equal("A", Read("ONLINE_RANK_V2", new { list = onlineList })[LiveEventKind.Rank]);
        // data.pb 中第 3 号字段是榜单条目，第 4、5 号字段分别是昵称和名次。
        string pb = Convert.ToBase64String(Convert.FromHexString("1A0522014228021A052201412801"));
        Assert.Equal("A", Read("ONLINE_RANK_V3", new { pb })[LiveEventKind.Rank]);
        string masked = Convert.ToBase64String(Convert.FromHexString("1A0722014128013801"));
        Assert.Equal("神秘人", Read("ONLINE_RANK_V3", new { pb = masked })[LiveEventKind.Rank]);
        Assert.Equal("神秘人", Read("ONLINE_RANK_V2", new
        {
            online_list = new[] { new { rank = 1, uname = "A", is_mystery = true } }
        })[LiveEventKind.Rank]);
        Assert.Empty(Read("ONLINE_RANK_V3", new { pb = "not base64" }));
        Assert.Empty(Read("ONLINE_RANK_V3", new { pb = "Gv8=" }));
        Assert.Empty(Read("ONLINE_RANK_V3", new { pb = new string('A', 140_000) }));
    }

    [Fact]
    public void RankingSummaryUsesOnlyAMatchingPublicLeaderName()
    {
        var row = new
        {
            uid = 7,
            uname = "夏夜…",
            rank = 1,
            is_mystery = false,
            uinfo = new { uid = 7, @base = new { name = "夏夜与繁星" } }
        };
        string First(object member) =>
            Read("ONLINE_RANK_V2", new { online_list = new[] { member } })[LiveEventKind.Rank];
        Assert.Equal("夏夜与繁星", First(row));
        Assert.Equal("夏夜…", First(row with { uid = 8 }));
        Assert.Equal("神秘人", First(row with { is_mystery = true }));
    }

    [Fact]
    public void RankingKeepsPublicPositionsAndNeverRestoresAnAnonymousName()
    {
        var data = new
        {
            online_list = new object[]
            {
                new { rank = 5, uname = "  五  " }, new { rank = 0, uname = "无效" },
                new { rank = 2, uname = "不可见" }, new { rank = 2, is_mystery = 1 },
                new { rank = "1", uname = "一" }, new { rank = 3, uname = "损坏\n昵称" },
                new { rank = 4, uname = "不可见", anon = new { } }, new { rank = 4, uname = "不可见" },
                new { rank = 6, uname = new string('字', 65) }, new { rank = long.MaxValue, uname = "越界" },
                new { rank = 7, uname = new string('字', 513) }
            }
        };
        List<LiveMessage> events = [];
        RoomEventReader.Read("ONLINE_RANK_V2", JsonSerializer.SerializeToElement(new
        {
            data
        }), DateTimeOffset.UnixEpoch, events.Add);
        LiveMessage row = Assert.Single(events);
        Assert.Equal("一", row.Text);
        Assert.NotNull(row.Ranking);
        Assert.Equal([new RankEntry(1, "一"), new(2, "神秘人"), new(4, "神秘人"), new(5, "五"),
            new(6, new string('字', 65))], row.Ranking);
    }

    [Fact]
    public void RankingIsBoundedByPositionRegardlessOfWireOrder()
    {
        var list = Enumerable.Range(1, RankEntry.MaxRank + 5).Reverse().Select(rank =>
            new { rank, uname = $"用户{rank}" });
        var data = new { list };
        List<LiveMessage> events = [];
        RoomEventReader.Read("ONLINE_RANK_V2", JsonSerializer.SerializeToElement(new
        {
            data
        }), DateTimeOffset.UnixEpoch, events.Add);
        IReadOnlyList<RankEntry>? ranking = Assert.Single(events).Ranking;
        Assert.NotNull(ranking);
        Assert.Equal(Enumerable.Range(1, RankEntry.MaxRank), ranking.Select(entry => entry.Rank));
    }
}
