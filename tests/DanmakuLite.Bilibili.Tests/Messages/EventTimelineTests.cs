using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class EventTimelineTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static void Receive(MessageTimeline timeline, object packet) =>
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(packet), Now, timeline.Accept);

    private static object Chat(string id, string text, string cmd = "DANMU_MSG") => new
    {
        cmd,
        msg_id = id,
        info = new object[] { Array.Empty<int>(), text, new object[] { 7, "甲" } }
    };

    private static LiveMessage Activity(LiveEventKind kind, int milliseconds, string? id = null) =>
        new(MessageKind.Interaction, "乙", "互动", Now.AddMilliseconds(milliseconds), id, UserId: 8)
        { Event = kind, Medal = new FanMedal("星", 1) };

    [Theory]
    [InlineData(LiveEventKind.Enter)]
    [InlineData(LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.GuardEntry)]
    [InlineData(LiveEventKind.Like)]
    public void RepeatedInteractionsKeepArrivalOrderAndOnlyMatchingIdsAreDeduplicated(LiveEventKind kind)
    {
        MessageTimeline timeline = new();
        LiveMessage first = Activity(kind, 0, "first");
        timeline.Accept(first);
        Receive(timeline, Chat("1", "聊天"));
        LiveMessage next = Activity(kind, 1, "next");
        timeline.Accept(next);
        timeline.Accept(next);
        LiveMessage repeat = Activity(kind, 1);
        timeline.Accept(repeat);
        timeline.Accept(repeat);

        TimelineEntry[] rows = timeline.Read();
        Assert.Equal([kind, LiveEventKind.Chat, kind, kind, kind], rows.Select(r => r.Message.Category));
        Assert.Equal([1L, 2L, 3L, 4L, 5L], rows.Select(row => row.Sequence));
        Assert.Equal([first, next, repeat, repeat], timeline.Read(MessageKind.Interaction).Select(row => row.Message));
    }

    [Fact]
    public void OutOfOrderActivitiesEvictOldRowsInArrivalOrder()
    {
        MessageTimeline timeline = new(2);
        timeline.Accept(Activity(LiveEventKind.Like, 0));
        Receive(timeline, Chat("1", "先"));
        Receive(timeline, Chat("2", "后"));
        LiveMessage current = Activity(LiveEventKind.Like, 2_000);
        LiveMessage older = Activity(LiveEventKind.Like, 1_000);
        timeline.Accept(current);
        timeline.Accept(older);
        Assert.Equal([current, older], timeline.Read().Select(row => row.Message));
    }

    [Fact]
    public void MutedInteractionsDoNotEvictChatOrReappearOnRestoringVisibility()
    {
        MessageTimeline timeline = new(3);
        Receive(timeline, Chat("1", "保留"));
        timeline.Accept(Activity(LiveEventKind.Enter, 0));
        timeline.SetVisibleEvents([]);
        Assert.Empty(timeline.Read());
        for (int i = 1; i < 8; i++)
        {
            timeline.Accept(Activity(LiveEventKind.Enter, i));
        }

        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.Enter]);
        timeline.Accept(Activity(LiveEventKind.Enter, 1_000));
        Assert.Equal("保留", Assert.Single(timeline.Read(MessageKind.Chat)).Message.Text);
        Assert.Equal([1, 1], timeline.Read(MessageKind.Interaction).Select(row => row.Message.Count));
    }

    [Fact]
    public void InitialStatisticsRequireExplicitVisibilityAndOnlyFillMissingCounters()
    {
        MessageTimeline timeline = new();
        Dictionary<LiveEventKind, string> values = new()
        {
            [LiveEventKind.LikeCount] = "0",
            [LiveEventKind.Watched] = "13",
            [LiveEventKind.Online] = "",
            [LiveEventKind.Chat] = "不属于统计",
        };
        Assert.Empty(timeline.MissingStatistics());
        timeline.SeedStatistics(values);
        Assert.Empty(timeline.ReadStatistics());
        timeline.SetVisibleEvents(
        [
            LiveEventKind.Chat,
            LiveEventKind.LikeCount,
            LiveEventKind.Watched,
            LiveEventKind.Online
        ]);
        long messages = timeline.Revision;
        long stats = timeline.StatisticsRevision;
        timeline.SeedStatistics(values);
        timeline.SeedStatistics(values);
        Assert.Equal(stats + 1, timeline.StatisticsRevision);
        Assert.Equal(messages, timeline.Revision);
        Assert.Empty(timeline.Read());
        Assert.Equal(LiveEventKind.Online, Assert.Single(timeline.MissingStatistics()));
        Dictionary<LiveEventKind, string> current = timeline.ReadStatistics();
        Assert.Equal(2, current.Count);
        Assert.Equal("0", current[LiveEventKind.LikeCount]);
        Assert.Equal("13", current[LiveEventKind.Watched]);
        Receive(timeline, new { cmd = "LIKE_INFO_V3_UPDATE", data = new { click_count = 1 } });
        Assert.Equal("1", timeline.ReadStatistics()[LiveEventKind.LikeCount]);
        timeline.ClearStatistics();
        Assert.Equal(3, timeline.MissingStatistics().Length);
    }

    [Fact]
    public void DelayedInitialStatisticsCannotOverwritePushesOrPopulateDisabledCounters()
    {
        MessageTimeline timeline = new();
        timeline.SetVisibleEvents([LiveEventKind.Watched, LiveEventKind.LikeCount]);
        Assert.Equal(2, timeline.MissingStatistics().Length);
        Receive(timeline, new { cmd = "WATCHED_CHANGE", data = new { num = 15 } });
        timeline.SetVisibleEvents([LiveEventKind.Watched]);
        long stats = timeline.StatisticsRevision;
        timeline.SeedStatistics(new Dictionary<LiveEventKind, string>
        {
            [LiveEventKind.Watched] = "12",
            [LiveEventKind.LikeCount] = "42",
        });
        Assert.Equal(stats, timeline.StatisticsRevision);
        Assert.Empty(timeline.MissingStatistics());
        timeline.SetVisibleEvents([LiveEventKind.Watched, LiveEventKind.LikeCount]);
        Assert.Equal("15", Assert.Single(timeline.ReadStatistics()).Value);
        Assert.Equal(LiveEventKind.LikeCount, Assert.Single(timeline.MissingStatistics()));
    }

    [Fact]
    public void CountersAreSnapshotsAndOnlyVisibleValueChangesRefreshStatistics()
    {
        MessageTimeline timeline = new(1);
        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.Watched]);
        Receive(timeline, Chat("1", "聊天"));
        long messages = timeline.Revision;
        long stats = timeline.StatisticsRevision;
        void Watched(int num) => Receive(timeline, new { cmd = "WATCHED_CHANGE", data = new { num } });

        Watched(10);
        Watched(10);
        Receive(timeline, new { cmd = "LIKE_INFO_V3_UPDATE", data = new { click_count = 5 } });
        Assert.Equal(stats + 1, timeline.StatisticsRevision);
        Assert.Equal("10", Assert.Single(timeline.ReadStatistics()).Value);
        Watched(11);
        Assert.Equal(stats + 2, timeline.StatisticsRevision);
        Assert.Equal("11", timeline.ReadStatistics()[LiveEventKind.Watched]);
        Assert.Equal(messages, timeline.Revision);
        Assert.Equal("聊天", Assert.Single(timeline.Read()).Message.Text);
        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.LikeCount]);
        Assert.Equal("5", Assert.Single(timeline.ReadStatistics()).Value);
        stats = timeline.StatisticsRevision;
        timeline.ClearStatistics();
        timeline.ClearStatistics();
        Assert.Equal(stats + 1, timeline.StatisticsRevision);
        Assert.Empty(timeline.ReadStatistics());
    }

    [Fact]
    public void RankPushKeepsZeroScoresAndProtectsNestedAnonymousProfiles()
    {
        MessageTimeline timeline = new();
        timeline.SetVisibleEvents([LiveEventKind.Rank]);
        var list = new[]
        {
            new { rank = 1, uname = "模拟观众", score = "0", uinfo = new { @base = new { is_mystery = true } } }
        };
        Receive(timeline, new { cmd = "ONLINE_RANK_V2", data = new { online_list = list } });
        RankEntry first = Assert.Single(timeline.ReadRanking());
        Assert.Equal("神秘人", first.Name);
        Assert.Equal(0, first.Score);

        // V3 的分数是字符串，用户资料的 base 也可能单独携带匿名标记。
        string pb = Convert.ToBase64String(Convert.FromHexString("1A0F1A0231322201412801420412022001"));
        Receive(timeline, new { cmd = "ONLINE_RANK_V3", data = new { pb } });
        RankEntry updated = Assert.Single(timeline.ReadRanking());
        Assert.Equal("神秘人", updated.Name);
        Assert.Equal(12, updated.Score);
    }

    [Fact]
    public void RankingChangesBelowFirstPlaceUseOnlyTheVisibleStatisticsRevision()
    {
        MessageTimeline timeline = new();
        Assert.Empty(timeline.ReadRanking());
        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        long stats = timeline.StatisticsRevision;
        // 同一份前两名榜单，V3 按第二、第一的顺序推送。
        string pb = Convert.ToBase64String(Convert.FromHexString("1A0522014228021A052201412801"));
        Receive(timeline, new { cmd = "ONLINE_RANK_V3", data = new { pb } });
        Assert.Equal(stats, timeline.StatisticsRevision);
        Assert.Empty(timeline.ReadRanking());
        timeline.SetVisibleEvents([LiveEventKind.Rank]);
        IReadOnlyList<RankEntry> first = timeline.ReadRanking();
        if (first is IList<RankEntry> snapshot)
        {
            Assert.True(snapshot.IsReadOnly);
            Assert.Throws<NotSupportedException>(() => snapshot[0] = new RankEntry(1, "外部写入"));
        }
        Assert.Equal([new RankEntry(1, "A"), new(2, "B")], first);
        long messages = timeline.Revision;
        stats = timeline.StatisticsRevision;
        var list = new[] { new { rank = 1, uname = "A" }, new { rank = 2, uname = "B" } };
        Receive(timeline, new { cmd = "ONLINE_RANK_V2", data = new { list } });
        Assert.Equal(stats, timeline.StatisticsRevision);
        Assert.Same(first, timeline.ReadRanking());
        pb = Convert.ToBase64String(Convert.FromHexString("1A07220142280238011A052201412801"));
        Receive(timeline, new { cmd = "ONLINE_RANK_V3", data = new { pb } });
        Assert.Equal(stats + 1, timeline.StatisticsRevision);
        Assert.Equal("A", timeline.ReadStatistics()[LiveEventKind.Rank]);
        Assert.Equal("神秘人", timeline.ReadRanking()[1].Name);
        Assert.Equal("B", first[1].Name);
        Assert.Equal(messages, timeline.Revision);
        Assert.Empty(timeline.Read());
    }

    [Fact]
    public void InvalidRankingsPreserveTheSnapshotButExplicitEmptyListsAndRoomResetClearIt()
    {
        MessageTimeline timeline = new();
        void Push(params object[] list) => Receive(timeline, new { cmd = "ONLINE_RANK_V2", data = new { list } });
        Push(new { rank = 1, uname = "一" });
        long stats = timeline.StatisticsRevision;
        Push(new { rank = 2, uname = "二" });
        Push(new { rank = 1, uname = "" });
        Receive(timeline, new { cmd = "ONLINE_RANK_V3", data = new { pb = "not base64" } });
        Assert.Equal(stats, timeline.StatisticsRevision);
        Assert.Equal("一", Assert.Single(timeline.ReadRanking()).Name);
        Push();
        Assert.Empty(timeline.ReadRanking());
        Assert.Equal("暂无", timeline.ReadStatistics()[LiveEventKind.Rank]);
        Push(new { rank = 1, uname = "甲" });
        string pb = Convert.ToBase64String(Convert.FromHexString("0A0B6F6E6C696E655F72616E6B"));
        Receive(timeline, new { cmd = "ONLINE_RANK_V3", data = new { pb } });
        Assert.Empty(timeline.ReadRanking());
        Assert.Equal("暂无", timeline.ReadStatistics()[LiveEventKind.Rank]);
        Push(new { rank = 1, uname = "乙" });
        timeline.ClearStatistics();
        Assert.Empty(timeline.ReadRanking());
        Assert.Empty(timeline.ReadStatistics());
    }

    [Fact]
    public void SocketAndRoomRefreshAnnounceEachTransitionOnce()
    {
        MessageTimeline timeline = new();
        Receive(timeline, new { cmd = "PREPARING" });
        timeline.Accept(Activity(LiveEventKind.LiveEnd, 3_000));
        timeline.Accept(Activity(LiveEventKind.LiveStart, 60_000));
        Receive(timeline, new { cmd = "LIVE" });
        Receive(timeline, new { cmd = "PREPARING" });
        Assert.Equal([LiveEventKind.LiveEnd, LiveEventKind.LiveStart, LiveEventKind.LiveEnd],
            timeline.Read().Select(row => row.Message.Event));
    }

    [Fact]
    public void CutOffKeepsItsReasonAndSuppressesTheSubsequentOfflinePoll()
    {
        MessageTimeline timeline = new();
        Receive(timeline, new { cmd = "CUT_OFF", msg = "平台原因" });
        timeline.Accept(Activity(LiveEventKind.LiveEnd, 3_000));
        LiveMessage cutoff = Assert.Single(timeline.Read()).Message;
        Assert.Equal(LiveEventKind.CutOff, cutoff.Event);
        Assert.Contains("平台原因", cutoff.Text);
    }

    [Fact]
    public void OnlyAnExplicitMessageIdCanRemoveChatAndSuppressRedelivery()
    {
        MessageTimeline timeline = new();
        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.Recall]);
        Receive(timeline, Chat("7", "保留"));
        Receive(timeline, Chat("8", "撤回"));
        Receive(timeline, new { cmd = "RECALL_DANMU_MSG", data = new { target_id = 7 } });
        Assert.Equal(2, timeline.Read(MessageKind.Chat).Length);
        Assert.Equal(LiveEventKind.Recall, Assert.Single(timeline.Read(MessageKind.Interaction)).Message.Event);
        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        Receive(timeline, new { cmd = "RECALL_DANMU_MSG", data = new { target_id = 7, msg_id = 8 } });
        Receive(timeline, Chat("8", "重复投递"));
        Receive(timeline, new { cmd = "RECALL_DANMU_MSG", data = new { msg_id = "future" } });
        Receive(timeline, Chat("future", "先撤回后到达"));
        Assert.Equal("保留", Assert.Single(timeline.Read()).Message.Text);
    }

    [Fact]
    public void MirrorIsASeparateChatCategoryAndCanBeDisabledWithoutLosingLocalChat()
    {
        MessageTimeline timeline = new();
        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        Receive(timeline, Chat("1", "未启用", "DANMU_MSG_MIRROR"));
        Receive(timeline, Chat("1", "本房弹幕"));
        timeline.SetVisibleEvents([LiveEventKind.Mirror]);
        Receive(timeline, new { msg = Chat("2", "跨房弹幕", "DANMU_MSG_MIRROR:4:0") });
        LiveMessage mirror = Assert.Single(timeline.Read(MessageKind.Chat)).Message;
        Assert.Equal(LiveEventKind.Mirror, mirror.Event);
        Assert.Equal("跨房弹幕", mirror.Text);
        Assert.Equal("甲", mirror.Nickname);
        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        Assert.Equal("本房弹幕", Assert.Single(timeline.Read()).Message.Text);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void RenewalClassificationWinsRegardlessOfDeliveryOrderAndVisibility(bool renewalFirst, bool showRenewals)
    {
        MessageTimeline timeline = new();
        timeline.SetVisibleEvents(showRenewals
            ? [LiveEventKind.Guard, LiveEventKind.GuardRenew]
            : [LiveEventKind.Guard]);
        LiveMessage purchase = Activity(LiveEventKind.Guard, 0, "order");
        LiveMessage renewal = Activity(LiveEventKind.GuardRenew, 1, "order");
        timeline.Accept(renewalFirst ? renewal : purchase);
        timeline.Accept(renewalFirst ? purchase : renewal);
        timeline.Accept(purchase);
        if (showRenewals)
        {
            Assert.Equal(renewal, Assert.Single(timeline.Read()).Message);
        }
        else
        {
            Assert.Empty(timeline.Read());
        }
    }
}
