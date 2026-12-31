using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public class MessageTimelineTests
{
    private static LiveMessage Event(MessageKind kind, string? id) =>
        new(kind, "昵称", "内容", DateTimeOffset.UnixEpoch, id);

    [Fact]
    public void ResizingKeepsNewestRowsPinsAndProtectedUnreadWithoutRecreatingThem()
    {
        MessageTimeline timeline = new();
        timeline.SetRetainedEvents([LiveEventKind.Gift]);
        timeline.Accept(Event(MessageKind.Gift, "gift"));
        timeline.Accept(Event(MessageKind.Chat, "pin"));
        timeline.Accept(Event(MessageKind.Chat, "old"));
        timeline.Accept(Event(MessageKind.Chat, "new"));
        TimelineEntry[] initial = timeline.Read();
        Assert.True(timeline.SetPinned(initial[1], true));
        long revision = timeline.Revision;

        timeline.Resize(1);
        Assert.True(timeline.Revision > revision);
        Assert.Equal([initial[0], initial[3]], timeline.Read());
        Assert.Same(initial[1], Assert.Single(timeline.ReadPinned()));
        timeline.SetRead(initial[0], true);
        Assert.Same(initial[3], Assert.Single(timeline.Read()));

        timeline.Resize(10000);
        timeline.Accept(Event(MessageKind.Chat, "new"));
        timeline.Accept(Event(MessageKind.Chat, "another"));
        Assert.Equal(["new", "another"], timeline.Read().Select(row => row.Message.Id));
        Assert.Throws<ArgumentOutOfRangeException>(() => timeline.Resize(0));
    }

    [Fact]
    public void ReusingRecentSlotsDoesNotOverwritePausedOrPinnedRecords()
    {
        MessageTimeline timeline = new(capacity: 1);
        timeline.SetVisibleEvents([LiveEventKind.Chat, LiveEventKind.Gift]);
        timeline.Accept(Event(MessageKind.Chat, "first"));
        TimelineEntry paused = Assert.Single(timeline.Read());
        timeline.SetRead(paused, true);

        List<TimelineEntry> snapshot = [];
        for (int i = 0; i < 50; i++)
        {
            timeline.Accept(Event(MessageKind.Chat, $"chat-{i}"));
            timeline.CopyVisibleTo(snapshot, includePins: true);
            Assert.Equal($"chat-{i}", Assert.Single(snapshot).Message.Id);
        }

        Assert.True(timeline.SetPinned(paused, true));
        timeline.Accept(Event(MessageKind.Gift, "last"));
        timeline.CopyVisibleTo(snapshot, includePins: true);

        Assert.Collection(snapshot, first => Assert.Same(paused, first), last => Assert.Equal("last", last.Message.Id));
        Assert.Equal("first", paused.Message.Id);
        Assert.True(paused.IsMarkedRead);
        Assert.Equal(1, paused.Sequence);
        timeline.CopyVisibleTo(snapshot, includePins: false);
        Assert.Equal("last", Assert.Single(snapshot).Message.Id);
    }

    [Fact]
    public void IndividualActivitiesKeepEachPersonsLevel()
    {
        foreach (LiveEventKind kind in new[]
        {
            LiveEventKind.Like,
            LiveEventKind.Enter,
            LiveEventKind.EntryEffect,
            LiveEventKind.GuardEntry
        })
        {
            MessageTimeline history = new();
            LiveMessage first = new(MessageKind.Interaction, "小夏", "互动", DateTimeOffset.UnixEpoch, UserId: 21)
            { Event = kind, WealthLevel = 28 };
            LiveMessage second = first with { UserId = 22, Nickname = "小秋", WealthLevel = 11 };
            history.Accept(first);
            history.Accept(second);
            Assert.Equal([first, second], history.Read().Select(row => row.Message));
        }
    }

    [Fact]
    public void DisabledSuperChatNoticesDoNotAffectDeliveryOrReadState()
    {
        MessageTimeline history = new();
        history.SetVisibleEvents([LiveEventKind.SuperChat]);
        history.Accept(Event(MessageKind.SuperChatDelete, "sc1"));
        history.Accept(Event(MessageKind.SuperChat, "sc1"));
        history.Accept(Event(MessageKind.SuperChat, "sc2"));
        TimelineEntry[] rows = history.Read();
        Assert.Equal(["sc1", "sc2"], rows.Select(row => row.Message.Id));
        history.SetRead(rows[1], true);
        long revision = history.Revision;
        history.Accept(Event(MessageKind.SuperChatDelete, "sc2"));
        history.Accept(Event(MessageKind.SuperChat, "sc2"));
        Assert.Equal(revision, history.Revision);
        Assert.Equal(rows, history.Read());
        Assert.True(rows[1].IsMarkedRead);
        Assert.Empty(history.ReadRecalledIds());
    }

    [Fact]
    public void EachSuperChatRecallHasAnIndependentNoticeAndMissingOriginalsUseTheId()
    {
        MessageTimeline history = new();
        history.SetVisibleEvents([LiveEventKind.SuperChat, LiveEventKind.SuperChatRecall]);
        LiveMessage original = Event(MessageKind.SuperChat, "sc-7") with { UserId = 48 };
        history.Accept(original);
        TimelineEntry sc = Assert.Single(history.Read());
        history.SetRead(sc, true);
        for (int i = 0; i < 2; i++)
        {
            history.Accept(Event(MessageKind.SuperChatDelete, "sc-7"));
            history.Accept(Event(MessageKind.SuperChatDelete, "sc-12"));
        }
        history.Accept(Event(MessageKind.SuperChat, "sc-12"));
        TimelineEntry[] notices = history.Read(MessageKind.Interaction);
        Assert.Equal(2, notices.Length);
        Assert.All(notices, row =>
        {
            Assert.Equal(LiveEventKind.SuperChatRecall, row.Message.Event);
            Assert.False(row.IsMarkedRead);
        });
        Assert.Equal(original.Nickname, notices[0].Message.Nickname);
        Assert.Equal(original.UserId, notices[0].Message.UserId);
        Assert.Contains(original.Text, notices[0].Message.Text);
        Assert.Contains("12", notices[1].Message.Text);
        Assert.Empty(notices[1].Message.Nickname);
        Assert.Same(sc, history.Read()[0]);
        Assert.True(sc.IsMarkedRead);
        Assert.False(sc.IsInvalidated);
        Assert.Equal(2, history.Read(MessageKind.SuperChat).Length);
        Assert.Empty(history.ReadRecalledIds());
    }

    [Fact]
    public void DeduplicationDoesNotSuppressRepeatedTextWithNoIdentifier()
    {
        MessageTimeline history = new();
        for (int i = 0; i < 2; i++)
        {
            history.Accept(Event(MessageKind.Gift, "gift:1"));
            history.Accept(Event(MessageKind.Chat, null));
        }
        Assert.Single(history.Read(MessageKind.Gift));
        Assert.Equal(2, history.Read(MessageKind.Chat).Length);
    }

    [Fact]
    public void BufferSizeIsBoundedUnderConcurrentDelivery()
    {
        MessageTimeline history = new(30);
        Parallel.For(0, 2000, i => history.Accept(Event(MessageKind.Chat, i.ToString())));
        Assert.Equal(Enumerable.Range(1971, 30).Select(i => (long)i), history.Read().Select(m => m.Sequence));
    }
}
