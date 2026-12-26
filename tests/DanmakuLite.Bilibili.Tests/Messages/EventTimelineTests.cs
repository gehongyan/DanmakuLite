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
        cmd, msg_id = id, info = new object[] { Array.Empty<int>(), text, new object[] { 7, "甲" } }
    };

    private static LiveMessage Activity(LiveEventKind kind, int milliseconds, string? id = null) =>
        new(MessageKind.Interaction, "乙", "互动", Now.AddMilliseconds(milliseconds), id, UserId: 8)
            { Event = kind, Medal = new FanMedal("星", 1) };

    [Theory]
    [InlineData(LiveEventKind.Enter, LiveEventKind.Like, "2 次进场")]
    [InlineData(LiveEventKind.Like, LiveEventKind.Enter, "收到 2 个赞")]
    public void TenSecondBatchesAreIndependentAndAnchoredAtTheFirstEvent(
        LiveEventKind kind, LiveEventKind other, string summary)
    {
        var timeline = new MessageTimeline();
        timeline.Accept(Activity(kind, 0, "first"));
        timeline.Accept(Activity(other, 1));
        Receive(timeline, Chat("1", "聊天"));
        var sequence = timeline.Read().Last().Sequence;
        var next = Activity(kind, 9_999, "next");
        timeline.Accept(next);
        timeline.Accept(next);
        var after = Activity(kind, 10_000, "after");
        timeline.Accept(after);

        var rows = timeline.Read();
        Assert.Equal([other, LiveEventKind.Chat, kind, kind], rows.Select(r => r.Message.Category));
        var merged = rows[2];
        Assert.True(merged.Sequence > sequence);
        Assert.Equal(summary, merged.Message.Text);
        Assert.Equal(2, merged.Message.Count);
        Assert.Equal(Now, merged.Message.SentAt);
        Assert.Empty(merged.Message.Nickname);
        Assert.Equal(0, merged.Message.UserId);
        Assert.Null(merged.Message.Medal);
        Assert.Equal(after, rows[3].Message);
    }

    [Fact]
    public void EvictedAndOutOfOrderActivitiesDoNotReviveAnOldBatch()
    {
        var timeline = new MessageTimeline(2);
        timeline.Accept(Activity(LiveEventKind.Like, 0));
        Receive(timeline, Chat("1", "先"));
        Receive(timeline, Chat("2", "后"));
        var current = Activity(LiveEventKind.Like, 2_000);
        var older = Activity(LiveEventKind.Like, 1_000);
        timeline.Accept(current);
        timeline.Accept(older);
        Assert.Equal([current, older], timeline.Read().Select(row => row.Message));
    }

    [Fact]
    public void MutedInteractionsDoNotEvictChatAndRestoringVisibilityStartsANewBatch()
    {
        var timeline = new MessageTimeline(3);
        Receive(timeline, Chat("1", "保留"));
        timeline.Accept(Activity(LiveEventKind.Enter, 0));
        timeline.SetVisibleEvents([]);
        Assert.Empty(timeline.Read());
        for (int i = 1; i < 8; i++) timeline.Accept(Activity(LiveEventKind.Enter, i));
        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.Enter]);
        timeline.Accept(Activity(LiveEventKind.Enter, 1_000));
        Assert.Equal("保留", Assert.Single(timeline.Read(MessageKind.Chat)).Message.Text);
        Assert.Equal([1, 1], timeline.Read(MessageKind.Interaction).Select(row => row.Message.Count));
    }

    [Fact]
    public void CountersAreSnapshotsAndOnlyVisibleValueChangesRefreshStatistics()
    {
        var timeline = new MessageTimeline(1);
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
    public void SocketAndRoomRefreshAnnounceEachTransitionOnce()
    {
        var timeline = new MessageTimeline();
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
        var timeline = new MessageTimeline();
        Receive(timeline, new { cmd = "CUT_OFF", msg = "平台原因" });
        timeline.Accept(Activity(LiveEventKind.LiveEnd, 3_000));
        var cutoff = Assert.Single(timeline.Read()).Message;
        Assert.Equal(LiveEventKind.CutOff, cutoff.Event);
        Assert.Contains("平台原因", cutoff.Text);
    }

    [Fact]
    public void OnlyAnExplicitMessageIdCanRemoveChatAndSuppressRedelivery()
    {
        var timeline = new MessageTimeline();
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
        var timeline = new MessageTimeline();
        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        Receive(timeline, Chat("1", "未启用", "DANMU_MSG_MIRROR"));
        Receive(timeline, Chat("1", "本房弹幕"));
        timeline.SetVisibleEvents([LiveEventKind.Mirror]);
        Receive(timeline, new { msg = Chat("2", "跨房弹幕", "DANMU_MSG_MIRROR:4:0") });
        var mirror = Assert.Single(timeline.Read(MessageKind.Chat)).Message;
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
        var timeline = new MessageTimeline();
        timeline.SetVisibleEvents(showRenewals ? [LiveEventKind.Guard, LiveEventKind.GuardRenew] : [LiveEventKind.Guard]);
        var purchase = Activity(LiveEventKind.Guard, 0, "order");
        var renewal = Activity(LiveEventKind.GuardRenew, 1, "order");
        timeline.Accept(renewalFirst ? renewal : purchase);
        timeline.Accept(renewalFirst ? purchase : renewal);
        timeline.Accept(purchase);
        if (showRenewals) Assert.Equal(renewal, Assert.Single(timeline.Read()).Message);
        else Assert.Empty(timeline.Read());
    }
}
