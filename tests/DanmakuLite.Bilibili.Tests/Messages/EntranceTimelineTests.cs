using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class EntranceTimelineTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(4);

    private static LiveMessage Arrival(long uid, int ms = 0, LiveEventKind kind = LiveEventKind.Enter) =>
        new(MessageKind.Interaction, $"用户{uid}", "进入了直播间", Start.AddMilliseconds(ms),
            $"{kind}-{uid}-{ms}", UserId: uid) { Event = kind, Medal = new FanMedal("星", 3) };

    [Theory]
    [InlineData(LiveEventKind.Enter)]
    [InlineData(LiveEventKind.EntryEffect)]
    public void SnapshotsPreserveIndividualEntrancesAndGroupIdentityAcrossUpdates(LiveEventKind kind)
    {
        var history = new MessageTimeline();
        var first = Arrival(7, 0, kind);
        var second = Arrival(8, 9_999, kind);
        var next = Arrival(9, 10_000, kind);
        history.Accept(first);
        var original = Assert.Single(history.Read());
        Assert.Equal(original.Sequence, original.EntranceGroupId);
        Assert.Equal(first, Assert.Single(original.Entrances!));
        history.Accept(second);
        var merged = Assert.Single(history.Read(MessageKind.Interaction));
        Assert.True(merged.Sequence > original.Sequence);
        Assert.Equal(original.EntranceGroupId, merged.EntranceGroupId);
        Assert.Equal(2, merged.Message.Count);
        Assert.Equal([first, second], merged.Entrances);
        Assert.Equal(first, Assert.Single(original.Entrances!));
        history.Accept(next);
        history.Accept(second);
        Assert.Collection(history.Read(), row => Assert.Same(merged, row), row =>
        {
            Assert.NotEqual(original.EntranceGroupId, row.EntranceGroupId);
            Assert.Equal(next, Assert.Single(row.Entrances!));
        });
        Assert.Equal(next, history.RecentEntrance(Lifetime));
    }

    [Fact]
    public void AHighTrafficGroupRetainsTheLatestHundredDetailsAndTheFullCount()
    {
        var history = new MessageTimeline();
        for (int i = 1; i <= 100; i++) history.Accept(Arrival(i, i));
        var original = Assert.Single(history.Read());
        for (int i = 101; i <= 2_000; i++) history.Accept(Arrival(i, i));
        var entry = Assert.Single(history.Read());
        Assert.Equal(Enumerable.Range(1, 100).Select(i => (long)i), original.Entrances!.Select(m => m.UserId));
        Assert.Equal(2_000, entry.Message.Count);
        Assert.Equal(Enumerable.Range(1_901, 100).Select(i => (long)i), entry.Entrances!.Select(m => m.UserId));
        Assert.Equal(2_000, history.RecentEntrance(Lifetime)!.UserId);
    }

    [Fact]
    public void NonEntranceSnapshotOnlyChangesForOtherActivityAndActualEviction()
    {
        var history = new MessageTimeline(3);
        history.Accept(new(MessageKind.Chat, "用户", "聊天", Start));
        var before = history.NonEntranceRevision;
        history.Accept(Arrival(1));
        history.Accept(Arrival(2, 1));
        history.Accept(Arrival(3, 2, LiveEventKind.EntryEffect));
        Assert.Equal(before, history.NonEntranceRevision);
        var chat = Assert.Single(history.Read(includeEntrances: false));
        Assert.Equal(0, chat.EntranceGroupId);
        Assert.Null(chat.Entrances);
        Assert.Empty(history.Read(MessageKind.Interaction, includeEntrances: false));
        history.Accept(Arrival(4, 10_000));
        Assert.True(history.NonEntranceRevision > before);
        Assert.Empty(history.Read(includeEntrances: false));
        history.Accept(new LiveMessage(MessageKind.Interaction, "甲", "赞", Start) { Event = LiveEventKind.Like });
        var like = Assert.Single(history.Read(MessageKind.Interaction, includeEntrances: false));
        Assert.Equal(LiveEventKind.Like, like.Message.Event);
        Assert.Null(like.Entrances);
    }

    [Fact]
    public void TipLifetimeUsesMonotonicReceiptTimeAndRedeliveryDoesNotExtendIt()
    {
        var clock = new EntranceClock();
        var history = new MessageTimeline(timeProvider: clock);
        var delayed = Arrival(1) with { SentAt = DateTimeOffset.UnixEpoch };
        Assert.Null(history.RecentEntrance(Lifetime));
        history.Accept(delayed);
        clock.Advance(Lifetime - TimeSpan.FromTicks(1));
        Assert.Equal(delayed, history.RecentEntrance(Lifetime));
        history.Accept(delayed);
        clock.Advance(TimeSpan.FromTicks(1));
        Assert.Null(history.RecentEntrance(Lifetime));
        var next = Arrival(2, 5);
        history.Accept(next);
        Assert.Null(history.RecentEntrance(TimeSpan.Zero));
        Assert.Equal(next, history.RecentEntrance(Lifetime));
    }

    [Fact]
    public void FilteringAndDisconnectClearTipsWithoutReplayingOrErasingEarlierGroups()
    {
        var history = new MessageTimeline();
        history.Accept(Arrival(1));
        history.SetVisibleEvents([LiveEventKind.EntryEffect]);
        history.Accept(Arrival(2));
        history.SetVisibleEvents([LiveEventKind.Enter, LiveEventKind.EntryEffect]);
        Assert.Null(history.RecentEntrance(Lifetime));
        history.Accept(Arrival(3));
        history.ClearStatistics();
        Assert.Null(history.RecentEntrance(Lifetime));
        history.Accept(Arrival(4));
        Assert.Equal([1L, 3L, 4L], history.Read().Select(row => Assert.Single(row.Entrances!).UserId));
    }

    [Theory]
    [InlineData(LiveEventKind.Enter, LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.EntryEffect, LiveEventKind.Enter)]
    public void PairedNotificationsAreShownOnceButNeverMergeAnonymousUsersOrLaterVisits(
        LiveEventKind first, LiveEventKind second)
    {
        var history = new MessageTimeline(timeProvider: new EntranceClock());
        var original = Arrival(8, 0, first);
        history.Accept(original);
        history.Accept(Arrival(8, 200, second));
        Assert.Equal(original, history.RecentEntrance(Lifetime));
        Assert.Single(history.Read());
        history.Accept(Arrival(8, 3_000, second));
        history.Accept(Arrival(0, 4_000, first));
        history.Accept(Arrival(0, 4_001, second));
        Assert.Equal(4, history.Read().Sum(row => row.Entrances!.Count));
    }

    [Fact]
    public void PairingUsesBothReceiptAndMessageTimeAndNeverSnoozesTheTip()
    {
        var clock = new EntranceClock();
        var history = new MessageTimeline(timeProvider: clock);
        var original = Arrival(8);
        history.Accept(original);
        clock.Advance(TimeSpan.FromSeconds(2));
        history.Accept(Arrival(8, 2_000, LiveEventKind.EntryEffect));
        Assert.Equal(original, history.RecentEntrance(Lifetime));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Null(history.RecentEntrance(Lifetime));
        var later = Arrival(8, 1_000, LiveEventKind.EntryEffect);
        history.Accept(later);
        Assert.Equal(later, history.RecentEntrance(Lifetime));
        Assert.Equal(2, history.Read().Length);
    }

    [Theory]
    [InlineData(LiveEventKind.Enter, LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.EntryEffect, LiveEventKind.Enter)]
    public void DisabledNotificationCannotSuppressTheEnabledOneOrReplayAnOldTip(
        LiveEventKind enabled, LiveEventKind disabled)
    {
        var history = new MessageTimeline(timeProvider: new EntranceClock());
        history.SetVisibleEvents([enabled]);
        history.Accept(Arrival(1, 0, disabled));
        var accepted = Arrival(1, 1, enabled);
        history.Accept(accepted);
        history.SetVisibleEvents([enabled, disabled]);
        Assert.Equal(accepted, history.RecentEntrance(Lifetime));
        history.Accept(Arrival(2, 2, disabled));
        history.SetVisibleEvents([enabled]);
        Assert.Null(history.RecentEntrance(Lifetime));
        Assert.Equal(accepted, Assert.Single(history.Read()).Message);
    }
}
