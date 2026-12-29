using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class EntranceTimelineTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(4);

    private static LiveMessage Arrival(long uid, int ms = 0, LiveEventKind kind = LiveEventKind.Enter) =>
        new(MessageKind.Interaction, $"用户{uid}", "进入了直播间", Start.AddMilliseconds(ms),
            $"{kind}-{uid}-{ms}", UserId: uid)
        { Event = kind, Medal = new FanMedal("星", 3) };

    [Theory]
    [InlineData(LiveEventKind.Enter)]
    [InlineData(LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.GuardEntry)]
    public void EachEntranceKeepsItsOwnRowAndRedeliveryDoesNotReplaceTheTip(LiveEventKind kind)
    {
        MessageTimeline history = new();
        LiveMessage first = Arrival(7, 0, kind);
        LiveMessage second = Arrival(8, 9_999, kind);
        LiveMessage next = Arrival(9, 10_000, kind);
        history.Accept(first);
        TimelineEntry original = Assert.Single(history.Read());
        Assert.True(original.IsEntrance);
        history.Accept(second);
        history.Accept(next);
        history.Accept(second);
        TimelineEntry[] rows = history.Read(MessageKind.Interaction);
        Assert.Same(original, rows[0]);
        Assert.Equal([first, second, next], rows.Select(row => row.Message));
        Assert.Equal([1L, 2L, 3L], rows.Select(row => row.Sequence));
        Assert.Equal(next, history.RecentEntrance(Lifetime));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACompleteNameInEitherEntranceSurvivesPairingAndKeepsTheGuardActions(bool guardFirst)
    {
        MessageTimeline history = new(timeProvider: new MessageClock());
        LiveMessage guard = Arrival(8, 10, LiveEventKind.GuardEntry) with { Nickname = "晨风与..." };
        LiveMessage visitor = Arrival(8, 12) with { Nickname = "晨风与星辰相伴" };
        history.Accept(guardFirst ? guard : visitor);
        TimelineEntry prior = Assert.Single(history.Read());
        history.SetRead(prior, true);
        history.SetPinned(prior, true);
        long order = prior.PinOrder;

        history.Accept(guardFirst ? visitor : guard);

        TimelineEntry entry = Assert.Single(history.Read());
        Assert.Equal(guard with { Nickname = visitor.Nickname }, entry.Message);
        Assert.Same(entry.Message, history.RecentEntrance(Lifetime));
        Assert.Same(entry, Assert.Single(history.ReadPinned()));
        Assert.Equal(order, entry.PinOrder);
        Assert.True(entry.IsMarkedRead);
    }

    [Fact]
    public void LateNameDoesNotReorderOrRestartAnEarlierEntrancePreview()
    {
        MessageClock clock = new();
        MessageTimeline history = new(timeProvider: clock);
        LiveMessage guard = Arrival(8, 0, LiveEventKind.GuardEntry) with { Nickname = "晚风…" };
        LiveMessage other = Arrival(9, 1000);
        history.Accept(guard);
        clock.Advance(TimeSpan.FromSeconds(1));
        history.Accept(other);
        history.Accept(Arrival(8, 1100) with { Nickname = "晚风拂过湖面" });

        TimelineEntry[] rows = history.Read().ToArray();
        Assert.Equal([1L, 2L], rows.Select(row => row.Sequence));
        Assert.Equal(guard with { Nickname = "晚风拂过湖面" }, rows[0].Message);
        Assert.Equal(other, history.RecentEntrance(Lifetime));
        Assert.Same(rows[0].Message, history.RecentEntrance(Lifetime, LiveEventKind.GuardEntry));
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Null(history.RecentEntrance(Lifetime, LiveEventKind.GuardEntry));
        Assert.Equal(other, history.RecentEntrance(Lifetime));
    }

    [Fact]
    public void PreviewChoosesLatestEligibleEntranceInReceiptOrderIncludingGuards()
    {
        MessageClock clock = new();
        MessageTimeline history = new(timeProvider: clock);
        LiveMessage enter = Arrival(1, 300);
        LiveMessage guard = Arrival(2, 200, LiveEventKind.GuardEntry);
        LiveMessage effect = Arrival(3, 100, LiveEventKind.EntryEffect);
        history.Accept(enter);
        history.Accept(guard);
        history.Accept(effect);
        Assert.Equal(guard, history.RecentEntrance(Lifetime, LiveEventKind.GuardEntry));
        Assert.Equal(guard, history.RecentEntrance(Lifetime, true, false, true));
        Assert.Equal(effect, history.RecentEntrance(Lifetime, false, true, true));
        Assert.Equal(effect, history.RecentEntrance(Lifetime, true, true, false));
        Assert.Equal(enter, history.RecentEntrance(Lifetime, true, false, false));
        Assert.Null(history.RecentEntrance(Lifetime, false, false, false));
        history.SetVisibleEvents([LiveEventKind.GuardEntry]);
        Assert.Equal(guard, history.RecentEntrance(Lifetime, true, true, true));
        Assert.Null(history.RecentEntrance(Lifetime, true, true, false));
        clock.Advance(Lifetime);
        Assert.Null(history.RecentEntrance(Lifetime, false, false, true));
    }

    [Theory]
    [InlineData(LiveEventKind.Enter, true)]
    [InlineData(LiveEventKind.Enter, false)]
    [InlineData(LiveEventKind.EntryEffect, true)]
    [InlineData(LiveEventKind.EntryEffect, false)]
    public void GuardEntranceWinsInEitherOrderAndPreservesTheOriginalState(LiveEventKind other, bool guardFirst)
    {
        MessageTimeline history = new(timeProvider: new MessageClock());
        history.SetVisibleEvents([other, LiveEventKind.GuardEntry]);
        LiveMessage guard = Arrival(8, 10, LiveEventKind.GuardEntry);
        LiveMessage arrival = Arrival(8, 20, other);
        history.Accept(guardFirst ? guard : arrival);
        TimelineEntry first = Assert.Single(history.Read());
        history.SetRead(first, true);
        history.SetPinned(first, true);
        long order = first.PinOrder;
        long revision = history.NonEntranceRevision;
        history.Accept(guardFirst ? arrival : guard);
        TimelineEntry row = Assert.Single(history.ReadWithPins());
        Assert.Same(row, Assert.Single(history.ReadPinned()));
        Assert.Equal(order, row.PinOrder);
        Assert.True(row.IsMarkedRead);
        Assert.Equal(guard, row.Message);
        Assert.True(row.IsEntrance);
        Assert.Equal(!guardFirst, history.NonEntranceRevision > revision);
        Assert.Null(history.RecentEntrance(Lifetime, other));
        Assert.Equal(guard, history.RecentEntrance(Lifetime));
        history.Accept(Arrival(8, 3_500, other));
        Assert.Equal(2, history.Read().Length);
    }

    [Fact]
    public void CaptainFilterHidesEarlierOtherRanksAndTheirPinsWithoutLosingStateOrReplayingTips()
    {
        MessageTimeline history = new(2, new MessageClock());
        LiveMessage governor = Arrival(1, 0, LiveEventKind.GuardEntry) with { GuardLevel = 1 };
        LiveMessage captain = Arrival(2, 1, LiveEventKind.GuardEntry) with { GuardLevel = 3 };
        LiveMessage admiral = Arrival(3, 2, LiveEventKind.GuardEntry) with { GuardLevel = 2 };
        history.SetVisibleEvents([LiveEventKind.GuardEntry]);
        history.Accept(governor);
        TimelineEntry first = Assert.Single(history.Read());
        history.SetRead(first, true);
        Assert.True(history.SetPinned(first, true));
        history.Accept(captain);
        TimelineEntry second = history.Read()[1];
        Assert.True(history.SetPinned(second, true));
        history.Accept(admiral);
        Assert.Equal([governor, captain, admiral], history.ReadWithPins().Select(row => row.Message));
        Assert.Equal(admiral, history.RecentEntrance(Lifetime));

        history.SetVisibleEvents([LiveEventKind.GuardEntry], captainOnly: true);
        Assert.Same(second, Assert.Single(history.Read()));
        Assert.Same(second, Assert.Single(history.ReadPinned()));
        Assert.Same(second, Assert.Single(history.ReadWithPins()));
        List<TimelineEntry> snapshot = new();
        history.CopyVisibleTo(snapshot, includePins: true);
        Assert.Same(second, Assert.Single(snapshot));
        Assert.Null(history.RecentEntrance(Lifetime));
        Assert.Null(history.RecentEntrance(Lifetime, LiveEventKind.GuardEntry));
        Assert.Null(history.RecentEntrance(Lifetime, false, false, true));

        history.SetVisibleEvents([LiveEventKind.GuardEntry]);
        Assert.Equal([governor, captain, admiral], history.ReadWithPins().Select(row => row.Message));
        Assert.Equal([second, first], history.ReadPinned());
        Assert.True(first.IsMarkedRead);
        Assert.Null(history.RecentEntrance(Lifetime));
    }

    [Fact]
    public void CaptainOnlyFiltersNewGuardArrivalsBeforePairingAndLeavesOtherSubscriptionsAlone()
    {
        MessageTimeline history = new(timeProvider: new MessageClock());
        LiveEventKind[] events =
        [
            LiveEventKind.GuardEntry,
            LiveEventKind.Enter,
            LiveEventKind.EntryEffect,
            LiveEventKind.GuardChat
        ];
        history.SetVisibleEvents(events, captainOnly: true);
        LiveMessage enter = Arrival(1);
        LiveMessage effect = Arrival(2, 2, LiveEventKind.EntryEffect);
        LiveMessage captain = Arrival(3, 4, LiveEventKind.GuardEntry) with { GuardLevel = 3 };
        LiveMessage chat = new(MessageKind.Chat, "甲", "你好", Start) { Event = LiveEventKind.GuardChat, GuardLevel = 1 };
        history.Accept(Arrival(1, 0, LiveEventKind.GuardEntry) with { GuardLevel = 1 });
        history.Accept(enter);
        history.Accept(effect);
        history.Accept(Arrival(2, 3, LiveEventKind.GuardEntry) with { GuardLevel = 2 });
        history.Accept(captain);
        history.Accept(chat);
        long revision = history.Revision;
        history.Accept(Arrival(4, 5, LiveEventKind.GuardEntry) with { Medal = new FanMedal("星", 12, 3) });
        Assert.Equal(revision, history.Revision);
        Assert.Equal([enter, effect, captain, chat], history.Read().Select(row => row.Message));
        Assert.Equal(captain, history.RecentEntrance(Lifetime));
        Assert.Equal(captain, history.RecentEntrance(Lifetime, false, false, true));
        Assert.Equal(effect, history.RecentEntrance(Lifetime, true, true, false));
        history.SetVisibleEvents(events);
        Assert.Equal([enter, effect, captain, chat], history.Read().Select(row => row.Message));
        history.SetVisibleEvents(events, captainOnly: true);
        Assert.Equal(captain, history.RecentEntrance(Lifetime, LiveEventKind.GuardEntry));
    }

    [Fact]
    public void HighTrafficKeepsOneRowPerEntranceUpToTheReplayCapacity()
    {
        MessageTimeline history = new(100);
        for (int i = 1; i <= 100; i++)
        {
            history.Accept(Arrival(i, i));
        }

        TimelineEntry[] original = history.Read();
        for (int i = 101; i <= 2_000; i++)
        {
            history.Accept(Arrival(i, i));
        }

        Assert.Equal(Enumerable.Range(1, 100).Select(i => (long)i), original.Select(row => row.Message.UserId));
        Assert.Equal(Enumerable.Range(1_901, 100).Select(i => (long)i), history.Read().Select(row =>
            row.Message.UserId));
        Assert.Equal(0, history.NonEntranceRevision);
        Assert.Equal(2_000, history.RecentEntrance(Lifetime)?.UserId);
    }

    [Fact]
    public void NonEntranceSnapshotOnlyChangesForOtherActivityAndActualEviction()
    {
        MessageTimeline history = new(4);
        history.Accept(new(MessageKind.Chat, "用户", "聊天", Start));
        long before = history.NonEntranceRevision;
        history.Accept(Arrival(1));
        history.Accept(Arrival(2, 1));
        history.Accept(Arrival(3, 2, LiveEventKind.EntryEffect));
        Assert.Equal(before, history.NonEntranceRevision);
        TimelineEntry chat = Assert.Single(history.Read(includeEntrances: false));
        Assert.False(chat.IsEntrance);
        Assert.Empty(history.Read(MessageKind.Interaction, includeEntrances: false));
        history.Accept(Arrival(4, 10_000));
        Assert.True(history.NonEntranceRevision > before);
        Assert.Empty(history.Read(includeEntrances: false));
        history.Accept(new LiveMessage(MessageKind.Interaction, "甲", "赞", Start) { Event = LiveEventKind.Like });
        TimelineEntry like = Assert.Single(history.Read(MessageKind.Interaction, includeEntrances: false));
        Assert.Equal(LiveEventKind.Like, like.Message.Event);
        Assert.False(like.IsEntrance);
    }

    [Fact]
    public void TipLifetimeUsesMonotonicReceiptTimeAndRedeliveryDoesNotExtendIt()
    {
        MessageClock clock = new();
        MessageTimeline history = new(timeProvider: clock);
        LiveMessage delayed = Arrival(1) with { SentAt = DateTimeOffset.UnixEpoch };
        Assert.Null(history.RecentEntrance(Lifetime));
        history.Accept(delayed);
        clock.Advance(Lifetime - TimeSpan.FromTicks(1));
        Assert.Equal(delayed, history.RecentEntrance(Lifetime));
        history.Accept(delayed);
        clock.Advance(TimeSpan.FromTicks(1));
        Assert.Null(history.RecentEntrance(Lifetime));
        LiveMessage next = Arrival(2, 5);
        history.Accept(next);
        Assert.Null(history.RecentEntrance(TimeSpan.Zero));
        Assert.Equal(next, history.RecentEntrance(Lifetime));
    }

    [Fact]
    public void FilteringAndDisconnectClearTipsWithoutReplayingOrErasingEarlierEntrances()
    {
        MessageTimeline history = new();
        history.Accept(Arrival(1));
        history.SetVisibleEvents([LiveEventKind.EntryEffect]);
        history.Accept(Arrival(2));
        history.SetVisibleEvents([LiveEventKind.Enter, LiveEventKind.EntryEffect]);
        Assert.Null(history.RecentEntrance(Lifetime));
        history.Accept(Arrival(3));
        history.ClearStatistics();
        Assert.Null(history.RecentEntrance(Lifetime));
        history.Accept(Arrival(4));
        Assert.Equal([1L, 3L, 4L], history.Read().Select(row => row.Message.UserId));
    }

    [Theory]
    [InlineData(LiveEventKind.Enter, LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.EntryEffect, LiveEventKind.Enter)]
    public void PairedNotificationsAreShownOnceButNeverMergeAnonymousUsersOrLaterVisits(
        LiveEventKind first, LiveEventKind second)
    {
        MessageTimeline history = new(timeProvider: new MessageClock());
        LiveMessage original = Arrival(8, 0, first);
        history.Accept(original);
        history.Accept(Arrival(8, 200, second));
        Assert.Equal(original, history.RecentEntrance(Lifetime));
        Assert.Single(history.Read());
        history.Accept(Arrival(8, 3_000, second));
        history.Accept(Arrival(0, 4_000, first));
        history.Accept(Arrival(0, 4_001, second));
        Assert.Equal(4, history.Read().Length);
    }

    [Fact]
    public void EachVisitPairsAtMostOnceEvenWhenTheDeliveryOrderReverses()
    {
        MessageTimeline history = new(timeProvider: new MessageClock());
        LiveMessage first = Arrival(8);
        LiveMessage second = Arrival(8, 600, LiveEventKind.EntryEffect);
        history.Accept(first);
        history.Accept(Arrival(8, 200, LiveEventKind.EntryEffect));
        history.Accept(second);
        history.Accept(Arrival(8, 700));
        Assert.Equal([first, second], history.Read().Select(row => row.Message));
        Assert.Equal(second, history.RecentEntrance(Lifetime));
    }

    [Theory]
    [InlineData(2_001, 1_000)]
    [InlineData(1_000, 2_001)]
    public void PairingRequiresBothReceiptAndMessageTimeToBeClose(int receivedMs, int sentMs)
    {
        MessageClock clock = new();
        MessageTimeline history = new(timeProvider: clock);
        history.Accept(Arrival(8));
        clock.Advance(TimeSpan.FromMilliseconds(receivedMs));
        LiveMessage later = Arrival(8, sentMs, LiveEventKind.EntryEffect);
        history.Accept(later);
        Assert.Equal(later, history.RecentEntrance(Lifetime));
        Assert.Equal(2, history.Read().Length);
    }

    [Fact]
    public void PairingAtTheBoundaryDoesNotExtendTheTip()
    {
        MessageClock clock = new();
        MessageTimeline history = new(timeProvider: clock);
        LiveMessage original = Arrival(8);
        history.Accept(original);
        clock.Advance(TimeSpan.FromSeconds(2));
        history.Accept(Arrival(8, 2_000, LiveEventKind.EntryEffect));
        Assert.Equal(original, history.RecentEntrance(Lifetime));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Null(history.RecentEntrance(Lifetime));
        Assert.Single(history.Read());
    }

    [Theory]
    [InlineData(LiveEventKind.Enter, LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.EntryEffect, LiveEventKind.Enter)]
    [InlineData(LiveEventKind.Enter, LiveEventKind.GuardEntry)]
    [InlineData(LiveEventKind.GuardEntry, LiveEventKind.Enter)]
    public void DisabledNotificationCannotSuppressTheEnabledOneOrReplayAnOldTip(
        LiveEventKind enabled, LiveEventKind disabled)
    {
        MessageTimeline history = new(timeProvider: new MessageClock());
        history.SetVisibleEvents([enabled]);
        history.Accept(Arrival(1, 0, disabled));
        LiveMessage accepted = Arrival(1, 1, enabled);
        history.Accept(accepted);
        history.SetVisibleEvents([enabled, disabled]);
        Assert.Equal(accepted, history.RecentEntrance(Lifetime));
        history.Accept(Arrival(2, 2, disabled));
        history.SetVisibleEvents([enabled]);
        Assert.Null(history.RecentEntrance(Lifetime));
        Assert.Equal(accepted, Assert.Single(history.Read()).Message);
    }
}
