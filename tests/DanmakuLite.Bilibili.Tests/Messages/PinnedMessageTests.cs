using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class PinnedMessageTests
{
    private static LiveMessage Message(MessageKind kind, string? id = null, LiveEventKind? activity = null) =>
        new(kind, "观众", "内容", DateTimeOffset.UnixEpoch, id) { Event = activity };

    private static void Chats(MessageTimeline timeline, int count)
    {
        for (int i = 0; i < count; i++)
        {
            timeline.Accept(Message(MessageKind.Chat, $"chat-{i}"));
        }
    }

    [Fact]
    public void EveryRowCanBePinnedAndReorderingDoesNotChangeTheFeedOrIdentity()
    {
        MessageTimeline timeline = new();
        timeline.Accept(Message(MessageKind.Chat));
        timeline.Accept(Message(MessageKind.Gift));
        timeline.Accept(Message(MessageKind.SuperChat, "sc"));
        timeline.Accept(Message(MessageKind.Interaction, activity: LiveEventKind.Enter));
        timeline.Accept(Message(MessageKind.Interaction, activity: LiveEventKind.Like));
        TimelineEntry[] rows = timeline.Read();
        HashSet<TimelineEntry> keys = rows.ToHashSet();
        long revision = timeline.Revision;
        foreach (TimelineEntry row in rows)
        {
            Assert.Equal(0, row.PinOrder);
            Assert.True(timeline.SetPinned(row, true));
            Assert.True(timeline.SetPinned(row, true));
            Assert.False(row.IsMarkedRead);
            Assert.Contains(row, keys);
        }
        Assert.Equal(revision + rows.Length, timeline.Revision);
        Assert.Equal(Enumerable.Reverse(rows), timeline.ReadPinned());
        Assert.True(timeline.SetPinned(rows[1], false));
        Assert.True(timeline.SetPinned(rows[1], false));
        Assert.Equal(0, rows[1].PinOrder);
        Assert.True(timeline.SetPinned(rows[1], true));
        Assert.True(rows[1].PinOrder > rows[^1].PinOrder);
        Assert.Equal(revision + rows.Length + 2, timeline.Revision);
        Assert.Same(rows[1], timeline.ReadPinned()[0]);
        Assert.Equal(rows, timeline.Read());
        Assert.Equal(rows, timeline.ReadWithPins());
    }

    [Fact]
    public void FullListRefusesNewPinsWithoutReplacingHiddenOrExistingOnes()
    {
        MessageTimeline timeline = new();
        timeline.Accept(Message(MessageKind.Gift, "gift"));
        Chats(timeline, 50);
        TimelineEntry[] rows = timeline.Read();
        foreach (TimelineEntry row in rows[..50])
        {
            Assert.True(timeline.SetPinned(row, true));
        }

        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        long revision = timeline.Revision;
        Assert.True(timeline.SetPinned(rows[1], true));
        Assert.False(timeline.SetPinned(rows[50], true));
        Assert.Equal(revision, timeline.Revision);
        Assert.Equal(0, rows[50].PinOrder);
        Assert.Equal(49, timeline.ReadPinned().Length);
        Assert.DoesNotContain(rows[0], timeline.ReadWithPins());
        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.Gift]);
        Assert.Same(rows[0], timeline.ReadPinned()[^1]);
        Assert.True(timeline.SetPinned(rows[1], false));
        Assert.True(timeline.SetPinned(rows[50], true));
        Assert.Same(rows[50], timeline.ReadPinned()[0]);
        Assert.Equal(50, timeline.ReadPinned().Length);
    }

    [Fact]
    public void PinsSurviveBothCapacityLimitsAndBatchReadWithoutUsingExtraFeedSlots()
    {
        MessageTimeline timeline = new();
        timeline.SetRetainedEvents([LiveEventKind.Gift]);
        timeline.Accept(Message(MessageKind.Chat, "first"));
        timeline.Accept(Message(MessageKind.Gift, "old"));
        timeline.Accept(Message(MessageKind.Gift, "retained"));
        TimelineEntry[] first = timeline.Read();
        foreach (TimelineEntry row in first)
        {
            Assert.True(timeline.SetPinned(row, true));
        }

        for (int i = 0; i < 999; i++)
        {
            timeline.Accept(Message(MessageKind.Gift, $"gift-{i}"));
        }

        Chats(timeline, 500);
        TimelineEntry[] regular = timeline.Read();
        Assert.Equal(1500, regular.Length);
        Assert.Same(first[2], regular[0]);
        Assert.True(timeline.SetPinned(regular[^1], true));
        TimelineEntry[] combined = timeline.ReadWithPins();
        Assert.Equal(Enumerable.Range(1, 1502).Select(n => (long)n), combined.Select(row => row.Sequence));
        List<TimelineEntry> buffer = [];
        timeline.CopyVisibleTo(buffer, includePins: true);
        Assert.Equal(combined, buffer);
        timeline.CopyVisibleTo(buffer, includePins: false);
        Assert.Equal(regular, buffer);
        TimelineEntry[] pins = timeline.ReadPinned();
        Assert.Equal(new[] { regular[^1], first[2], first[1], first[0] }, pins);
        timeline.MarkRead(combined);
        Assert.All(pins, row => Assert.True(row.IsMarkedRead));
        Assert.Equal(500, timeline.Read().Length);
        Assert.Equal(503, timeline.ReadWithPins().Length);
        timeline.SetRead(first[2], false);
        Assert.False(first[2].IsMarkedRead);
        Assert.Same(first[2], timeline.Read()[0]);
        Assert.Equal(pins, timeline.ReadPinned());
        Assert.True(timeline.SetPinned(first[0], false));
        Assert.DoesNotContain(first[0], timeline.ReadWithPins());
        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        timeline.CopyVisibleTo(buffer, includePins: true);
        Assert.Equal(timeline.ReadWithPins(), buffer);
        Assert.All(buffer, entry => Assert.Equal(MessageKind.Chat, entry.Message.Kind));
    }

    [Fact]
    public void PausedRowsCanBePinnedButCopiesForeignRowsAndRecalledRowsCannot()
    {
        MessageTimeline timeline = new(1);
        MessageTimeline other = new(1);
        LiveMessage message = Message(MessageKind.Chat, "original");
        timeline.Accept(message);
        other.Accept(message);
        TimelineEntry original = Assert.Single(timeline.Read());
        Chats(timeline, 8);
        Assert.False(timeline.SetPinned(new TimelineEntry(original.Sequence, message), true));
        Assert.False(timeline.SetPinned(Assert.Single(other.Read()), true));
        Assert.False(timeline.SetPinned(original with { }, true));
        Assert.True(timeline.SetPinned(original, true));
        Assert.False(timeline.SetPinned(original with { }, false));
        Assert.Same(original, Assert.Single(timeline.ReadPinned()));
        Assert.True(timeline.SetPinned(original, false));
        timeline.Accept(Message(MessageKind.ChatRecall, "original"));
        Assert.False(timeline.SetPinned(original, true));
    }

    [Fact]
    public void AnExpiredPinnedChatRejectsDuplicatesAndOnlyTheMatchingRecallRemovesIt()
    {
        MessageTimeline timeline = new(1);
        timeline.Accept(Message(MessageKind.Chat, "original"));
        TimelineEntry original = Assert.Single(timeline.Read());
        Assert.True(timeline.SetPinned(original, true));
        Chats(timeline, 10);
        timeline.Accept(original.Message);
        Assert.Equal("chat-9", Assert.Single(timeline.Read()).Message.Id);
        timeline.Accept(Message(MessageKind.SuperChatDelete, "original"));
        Assert.Same(original, Assert.Single(timeline.ReadPinned()));
        timeline.SetVisibleEvents([]);
        timeline.Accept(Message(MessageKind.ChatRecall, "original"));
        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.SuperChat]);
        Assert.True(original.IsInvalidated);
        Assert.Equal(0, original.PinOrder);
        Assert.False(timeline.SetPinned(original, true));
        Assert.Empty(timeline.ReadPinned());
        Assert.Equal(timeline.Read(), timeline.ReadWithPins());
    }

    [Fact]
    public void AnExpiredPinnedSuperChatKeepsItsContentOrderAndStatusAfterRecall()
    {
        MessageTimeline timeline = new(1);
        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.SuperChat, LiveEventKind.SuperChatRecall]);
        LiveMessage message = Message(MessageKind.SuperChat, "sc-7");
        timeline.Accept(message);
        TimelineEntry original = Assert.Single(timeline.Read());
        Assert.True(timeline.SetPinned(original, true));
        timeline.SetRead(original, true);
        long order = original.PinOrder;
        Chats(timeline, 10);
        timeline.Accept(Message(MessageKind.SuperChatDelete, "sc-7"));
        LiveMessage notice = Assert.Single(timeline.Read()).Message;
        Assert.Equal(LiveEventKind.SuperChatRecall, notice.Event);
        Assert.Equal(message.Nickname, notice.Nickname);
        Assert.Contains(message.Text, notice.Text);
        Assert.Same(original, Assert.Single(timeline.ReadPinned()));
        Assert.Same(message, original.Message);
        Assert.True(original.IsMarkedRead);
        Assert.Equal(order, original.PinOrder);
        Assert.False(original.IsInvalidated);
        Assert.True(timeline.SetPinned(original, false));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void GuardRenewalInheritsTheOldPinOrderAndReadStateEvenWhenHidden(bool read, bool protect)
    {
        MessageTimeline timeline = new(1);
        if (protect)
        {
            timeline.SetRetainedEvents([LiveEventKind.Guard, LiveEventKind.GuardRenew]);
        }

        timeline.Accept(Message(MessageKind.Interaction, "order", LiveEventKind.Guard));
        TimelineEntry purchase = Assert.Single(timeline.Read());
        timeline.SetRead(purchase, read);
        Assert.True(timeline.SetPinned(purchase, true));
        long order = purchase.PinOrder;
        Chats(timeline, 8);
        TimelineEntry chat = Assert.Single(timeline.Read(MessageKind.Chat));
        Assert.True(timeline.SetPinned(chat, true));
        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        LiveMessage renewal = Message(MessageKind.Interaction, "order", LiveEventKind.GuardRenew);
        timeline.Accept(renewal);
        timeline.Accept(renewal);
        Assert.True(purchase.IsInvalidated);
        Assert.Equal(0, purchase.PinOrder);
        Assert.False(timeline.SetPinned(purchase, true));
        Assert.Same(chat, Assert.Single(timeline.ReadPinned()));
        if (!protect)
        {
            Assert.Same(chat, Assert.Single(timeline.Read()));
        }

        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.GuardRenew]);
        TimelineEntry[] pins = timeline.ReadPinned();
        Assert.Equal(2, pins.Length);
        Assert.Same(chat, pins[0]);
        Assert.Equal(renewal, pins[1].Message);
        Assert.Equal(read, pins[1].IsMarkedRead);
        Assert.Equal(order, pins[1].PinOrder);
        Assert.Equal(pins, timeline.ReadWithPins());
    }
}
