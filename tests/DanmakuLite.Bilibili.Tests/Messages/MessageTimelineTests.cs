using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public class MessageTimelineTests
{
    private static LiveMessage Event(MessageKind kind, string? id) =>
        new(kind, "昵称", "内容", DateTimeOffset.UnixEpoch, id);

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
