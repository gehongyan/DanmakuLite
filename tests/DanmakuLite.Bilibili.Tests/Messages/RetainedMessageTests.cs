using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class RetainedMessageTests
{
    private static readonly LiveEventKind[] Important =
        [LiveEventKind.Gift, LiveEventKind.SuperChat, LiveEventKind.Guard, LiveEventKind.GuardRenew];

    private static LiveMessage Message(LiveEventKind category, string? id) => new(
        category switch
        {
            LiveEventKind.Chat => MessageKind.Chat,
            LiveEventKind.Gift => MessageKind.Gift,
            LiveEventKind.SuperChat => MessageKind.SuperChat,
            _ => MessageKind.Interaction
        }, "观众", "内容", DateTimeOffset.UnixEpoch, id) { Event = category };

    private static void Chats(MessageTimeline timeline, int count, string prefix = "chat")
    {
        for (int i = 0; i < count; i++) timeline.Accept(Message(LiveEventKind.Chat, $"{prefix}-{i}"));
    }

    [Fact]
    public void RetainedAndRecentRowsShareInstancesAndNeverOverlap()
    {
        var timeline = new MessageTimeline(3);
        timeline.SetRetainedEvents([.. Important, LiveEventKind.Chat, LiveEventKind.Enter, LiveEventKind.Like]);
        foreach (var kind in Important) timeline.Accept(Message(kind, kind.ToString()));
        var original = timeline.Read();
        Assert.Equal(Important, original.Select(row => row.Message.Category!.Value));
        timeline.Accept(Message(LiveEventKind.Enter, "arrival"));
        timeline.Accept(Message(LiveEventKind.Like, "like"));
        Chats(timeline, 30);
        var rows = timeline.Read();
        Assert.Equal([1L, 2L, 3L, 4L, 34L, 35L, 36L], rows.Select(row => row.Sequence));
        for (int i = 0; i < original.Length; i++) Assert.Same(original[i], rows[i]);
        Assert.Equal([original[2], original[3]], timeline.Read(MessageKind.Interaction, includeEntrances: false));
        Assert.Same(original[0], Assert.Single(timeline.Read(MessageKind.Gift)));
        foreach (var entry in original) timeline.Accept(entry.Message);
        Assert.Equal(rows, timeline.Read());
    }

    [Fact]
    public void TheLatestThousandUnreadItemsAreIndependentOfTheFiveHundredRecentRows()
    {
        var timeline = new MessageTimeline();
        timeline.SetRetainedEvents(Important);
        for (int i = 0; i < 1_050; i++) timeline.Accept(Message(Important[i % 4], $"item-{i}"));
        Chats(timeline, 500);
        Assert.Equal(Enumerable.Range(51, 1_500).Select(i => (long)i), timeline.Read().Select(row => row.Sequence));
        timeline.MarkRead(timeline.Read());
        Assert.Equal(500, timeline.Read().Length);
        Assert.All(timeline.Read(), row => Assert.True(row.IsMarkedRead));
    }

    [Fact]
    public void PresetsSuspendProtectionWithoutDiscardingPreviousUnreadItems()
    {
        var timeline = new MessageTimeline(1);
        timeline.Accept(Message(LiveEventKind.Gift, "current"));
        var original = Assert.Single(timeline.Read());
        timeline.SetRetainedEvents([LiveEventKind.Gift]);
        Chats(timeline, 2);
        Assert.Same(original, Assert.Single(timeline.Read(MessageKind.Gift)));
        timeline.SetRetainedEvents([]);
        Assert.Empty(timeline.Read(MessageKind.Gift));
        timeline.Accept(Message(LiveEventKind.Gift, "disabled"));
        Chats(timeline, 8, "during");
        timeline.SetRetainedEvents(Important);
        Assert.Same(original, Assert.Single(timeline.Read(MessageKind.Gift)));
    }

    [Fact]
    public void HiddenProtectedMessagesSurviveUntilTheCategoryIsShownAgain()
    {
        var timeline = new MessageTimeline(1);
        timeline.SetRetainedEvents(Important);
        timeline.SetVisibleEvents([LiveEventKind.Chat]);
        foreach (var kind in Important) timeline.Accept(Message(kind, kind.ToString()));
        Chats(timeline, 10);
        Assert.Equal(MessageKind.Chat, Assert.Single(timeline.Read()).Message.Kind);
        timeline.SetVisibleEvents(Important);
        Assert.Equal(Important, timeline.Read().Select(row => row.Message.Category!.Value));
    }

    [Fact]
    public void MarkingWorksWithoutRetentionAndEnablingItDoesNotReviveReadItems()
    {
        var timeline = new MessageTimeline(2);
        timeline.Accept(Message(LiveEventKind.Chat, "ordinary"));
        timeline.Accept(Message(LiveEventKind.Gift, "gift"));
        var snapshot = timeline.Read();
        timeline.MarkRead(snapshot);
        Assert.All(snapshot, entry => Assert.True(entry.IsMarkedRead));
        timeline.SetRead(snapshot[0], false);
        Assert.False(snapshot[0].IsMarkedRead);
        timeline.SetRetainedEvents(Important);
        Chats(timeline, 4);
        Assert.Empty(timeline.Read(MessageKind.Gift));
        timeline.SetRead(snapshot[1], false);
        Assert.Same(snapshot[1], Assert.Single(timeline.Read(MessageKind.Gift)));
    }

    [Fact]
    public void SingleAndBatchReadUseSnapshotIdentityAndUndoRestoresSequenceOrder()
    {
        var timeline = new MessageTimeline(2);
        timeline.SetRetainedEvents(Important);
        timeline.Accept(Message(LiveEventKind.Gift, null));
        timeline.Accept(Message(LiveEventKind.SuperChat, "sc"));
        var original = timeline.Read();
        var keys = original.ToHashSet();
        var foreign = new MessageTimeline(2);
        foreign.SetRetainedEvents(Important);
        foreign.Accept(original[0].Message);
        timeline.SetRead(Assert.Single(foreign.Read()), true);
        Assert.False(original[0].IsMarkedRead);
        Assert.False(Assert.Single(foreign.Read()).IsMarkedRead);
        timeline.SetRead(original[0], true);
        Assert.Contains(original[0], keys);
        Assert.Same(original[0], timeline.Read()[0]);
        timeline.SetRead(original[0], false);
        Chats(timeline, 3);
        var snapshot = timeline.Read();
        var next = Message(LiveEventKind.Gift, "after");
        timeline.Accept(next);
        long before = timeline.Revision;
        timeline.MarkRead(snapshot);
        timeline.MarkRead(snapshot);
        Assert.Equal(before + 1, timeline.Revision);
        Assert.All(snapshot, entry => Assert.True(entry.IsMarkedRead));
        Assert.False(timeline.Read()[^1].IsMarkedRead);
        Assert.Equal(next, Assert.Single(timeline.Read(MessageKind.Gift)).Message);
        timeline.SetRead(original[1], false);
        timeline.SetRead(original[0], false);
        Assert.Equal([1L, 2L, 5L, 6L], timeline.Read().Select(row => row.Sequence));
        Assert.Same(original[0], timeline.Read()[0]);
        Assert.False(original[1].IsMarkedRead);
    }

    [Fact]
    public void AProtectedSuperChatSurvivesRecallAndRedeliveryAfterOrdinaryTraffic()
    {
        var timeline = new MessageTimeline(1);
        timeline.SetVisibleEvents([LiveEventKind.SuperChat, LiveEventKind.SuperChatRecall, LiveEventKind.Chat]);
        timeline.SetRetainedEvents(Important);
        var message = Message(LiveEventKind.SuperChat, "sc");
        timeline.Accept(message);
        var original = Assert.Single(timeline.Read());
        // 原消息的编号即将被普通去重队列淘汰，此时才收到撤回。
        Chats(timeline, 3);
        timeline.Accept(new(MessageKind.SuperChatDelete, "", "", DateTimeOffset.UnixEpoch, "sc"));
        Assert.False(original.IsInvalidated);
        Assert.Contains(message.Text, Assert.Single(timeline.Read(MessageKind.Interaction)).Message.Text);
        Chats(timeline, 1, "next");
        timeline.Accept(message);
        Assert.Same(original, Assert.Single(timeline.Read(MessageKind.SuperChat)));
        Chats(timeline, 30, "burst");
        timeline.Accept(message);
        Assert.Same(original, Assert.Single(timeline.Read(MessageKind.SuperChat)));
        Assert.Empty(timeline.ReadRecalledIds());
    }

    [Fact]
    public void RecallsBeforeDeliveryHaveTheirOwnBoundedHistory()
    {
        var timeline = new MessageTimeline(1);
        for (int i = 0; i < 5; i++)
            timeline.Accept(new(MessageKind.ChatRecall, "", "", DateTimeOffset.UnixEpoch, $"gone-{i}"));
        Chats(timeline, 10);
        timeline.Accept(Message(LiveEventKind.Chat, "gone-1"));
        Assert.Equal("chat-9", Assert.Single(timeline.Read()).Message.Id);
        Assert.Equal(["gone-1", "gone-2", "gone-3", "gone-4"], timeline.ReadRecalledIds().Order());
    }

    [Fact]
    public void OldSuperChatRemainsEditableEvenWithAnEmptyRecentWindow()
    {
        var timeline = new MessageTimeline(1);
        timeline.SetRetainedEvents(Important);
        timeline.Accept(Message(LiveEventKind.SuperChat, "sc"));
        var sc = Assert.Single(timeline.Read());
        Chats(timeline, 10);
        timeline.Accept(new(MessageKind.ChatRecall, "", "", DateTimeOffset.UnixEpoch, "chat-9"));
        Assert.Same(sc, Assert.Single(timeline.Read()));
        timeline.Accept(new(MessageKind.ChatRecall, "", "", DateTimeOffset.UnixEpoch, "sc"));
        Assert.Same(sc, Assert.Single(timeline.Read()));
        timeline.Accept(new(MessageKind.SuperChatDelete, "", "", DateTimeOffset.UnixEpoch, "sc"));
        timeline.SetRead(sc, true);
        Assert.True(sc.IsMarkedRead);
        timeline.SetRead(sc, false);
        timeline.Accept(sc.Message);
        Assert.Same(sc, Assert.Single(timeline.Read()));
        Assert.DoesNotContain("sc", timeline.ReadRecalledIds());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADelayedRenewalOnlyInheritsProtectionIfRenewalsWereProtected(bool protectRenewals)
    {
        var timeline = new MessageTimeline(1);
        timeline.SetRetainedEvents(protectRenewals ? Important : [LiveEventKind.Guard]);
        timeline.Accept(Message(LiveEventKind.Guard, "order"));
        var initial = Assert.Single(timeline.Read());
        Chats(timeline, 6);
        timeline.SetRetainedEvents([]);
        timeline.Accept(Message(LiveEventKind.GuardRenew, "order"));
        var corrected = Assert.Single(timeline.Read());
        Assert.True(initial.IsInvalidated);
        Assert.False(corrected.IsInvalidated);
        Assert.Equal(LiveEventKind.GuardRenew, corrected.Message.Event);
        Chats(timeline, 6, "later");
        timeline.SetRetainedEvents(Important);
        if (protectRenewals) Assert.Same(corrected, Assert.Single(timeline.Read(MessageKind.Interaction)));
        else Assert.Empty(timeline.Read(MessageKind.Interaction));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenewalCanBeProtectedAfterAnUnprotectedPurchaseLeftTheRecentWindow(bool marked)
    {
        var timeline = new MessageTimeline(1);
        timeline.SetRetainedEvents([LiveEventKind.GuardRenew]);
        timeline.Accept(Message(LiveEventKind.Guard, "order"));
        var purchase = Assert.Single(timeline.Read());
        timeline.SetRead(purchase, marked);
        Chats(timeline, 1);
        Assert.Empty(timeline.Read(MessageKind.Interaction));
        var renewal = Message(LiveEventKind.GuardRenew, "order");
        timeline.Accept(renewal);
        timeline.Accept(renewal);
        var corrected = Assert.Single(timeline.Read());
        Assert.Equal(renewal, corrected.Message);
        Assert.True(purchase.IsInvalidated);
        Assert.Equal(marked, corrected.IsMarkedRead);
        Chats(timeline, 5, "later");
        if (marked) Assert.Empty(timeline.Read(MessageKind.Interaction));
        else Assert.Same(corrected, Assert.Single(timeline.Read(MessageKind.Interaction)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenewalUpgradesOnePurchaseAndPreservesReadState(bool marked)
    {
        var timeline = new MessageTimeline(1);
        timeline.SetRetainedEvents(Important);
        timeline.Accept(Message(LiveEventKind.Guard, "order"));
        var purchase = Assert.Single(timeline.Read());
        if (marked) timeline.SetRead(purchase, true);
        else Chats(timeline, 10);
        var renewal = Message(LiveEventKind.GuardRenew, "order");
        timeline.Accept(renewal);
        timeline.Accept(renewal);
        timeline.Accept(purchase.Message);
        var upgraded = Assert.Single(timeline.Read());
        Assert.Equal(renewal, upgraded.Message);
        Assert.Equal(marked, upgraded.IsMarkedRead);
        timeline.SetRead(purchase, false);
        Chats(timeline, 2, "after");
        if (marked) Assert.Empty(timeline.Read(MessageKind.Interaction));
        else Assert.Same(upgraded, Assert.Single(timeline.Read(MessageKind.Interaction)));
    }
}
