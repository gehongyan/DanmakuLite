using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public class MessageTimelineTests
{
    private static LiveMessage Event(MessageKind kind, string? id) =>
        new(kind, "昵称", "内容", DateTimeOffset.UnixEpoch, id);

    [Fact]
    public void CombinedActivityDoesNotInheritTheFirstPersonsLevel()
    {
        foreach (var kind in new[] { LiveEventKind.Like, LiveEventKind.Enter, LiveEventKind.EntryEffect })
        {
            var history = new MessageTimeline();
            var first = new LiveMessage(MessageKind.Interaction, "小夏", "互动", DateTimeOffset.UnixEpoch, UserId: 21)
                { Event = kind, WealthLevel = 28 };
            history.Accept(first);
            history.Accept(first with { UserId = 22, Nickname = "小秋", WealthLevel = 11 });
            var row = Assert.Single(history.Read());
            Assert.Equal(0, row.Message.UserId);
            Assert.Equal(0, row.Message.WealthLevel);
            if (kind != LiveEventKind.Like)
                Assert.Equal([28, 11], row.Entrances!.Select(message => message.WealthLevel));
        }
    }

    [Fact]
    public void RecallWorksBeforeAndAfterDelivery()
    {
        var history = new MessageTimeline();
        history.Accept(Event(MessageKind.SuperChatDelete, "sc1"));
        history.Accept(Event(MessageKind.SuperChat, "sc1"));
        history.Accept(Event(MessageKind.SuperChat, "sc2"));
        Assert.Equal("sc2", Assert.Single(history.Read(MessageKind.SuperChat)).Message.Id);
        history.Accept(Event(MessageKind.SuperChatDelete, "sc2"));
        history.Accept(Event(MessageKind.SuperChat, "sc2"));
        Assert.Empty(history.Read());
    }

    [Fact]
    public void DeduplicationDoesNotSuppressRepeatedTextWithNoIdentifier()
    {
        var history = new MessageTimeline();
        for (var i = 0; i < 2; i++)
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
        var history = new MessageTimeline(30);
        Parallel.For(0, 2000, i => history.Accept(Event(MessageKind.Chat, i.ToString())));
        Assert.Equal(Enumerable.Range(1971, 30).Select(i => (long)i), history.Read().Select(m => m.Sequence));
    }
}
