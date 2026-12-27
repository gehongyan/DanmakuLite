using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Translation;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Tests.Translation;

public sealed class IncomingChatTranslationTests
{
    private static ChatLine Line(long sequence, string text, MessageKind kind = MessageKind.Chat,
        IReadOnlyList<ChatEmoticon>? emotes = null, LiveEventKind? category = null) =>
        new(new TimelineEntry(sequence, new LiveMessage(kind, "只在本地显示的昵称", text, DateTimeOffset.UnixEpoch)
        {
            Medal = new FanMedal("灯牌", 12),
            Emoticons = emotes,
            Event = category
        }));

    [Fact]
    public async Task DisabledByDefaultAndOnlyVisibleTextIsShared()
    {
        List<string> sent = new();
        IncomingChatTranslation queue = new();
        queue.Enqueue(Line(1, "开启之前的消息"));
        queue.Configure((text, _) =>
        {
            sent.Add(text);
            return Task.FromResult("你好");
        }, showOriginal: true);
        ChatEmoticon emote = new("[花]", "https://i0.hdslb.com/flower.png");
        queue.Enqueue(Line(2, "在可见区域外"));
        queue.Enqueue(Line(3, "SC", MessageKind.SuperChat));
        queue.Enqueue(Line(4, "礼物", MessageKind.Gift));
        queue.Enqueue(Line(5, "[花][花]", emotes: [emote]));
        queue.Enqueue(Line(6, "😄🎉"));
        queue.Enqueue(Line(7, "[鼓掌]", category: LiveEventKind.EmoticonChat));
        queue.Enqueue(Line(8, "[赞]", category: LiveEventKind.GuardEmoticonChat));
        ChatLine visible = Line(9, "[花] hello", emotes: [emote], category: LiveEventKind.GuardChat);
        queue.Enqueue(visible);
        await queue.TickAsync(line => line.Sequence != 2);
        Assert.Equal(["hello"], sent);
        Assert.Equal("[花] hello", visible.Text);
        Assert.Equal("你好", visible.Translation);
        Assert.True(visible.ShowOriginal);
    }

    [Fact]
    public async Task BurstsRetainOnlyThreeRecentRowsAndStartAtMostOncePerSecond()
    {
        ManualClock clock = new();
        IncomingChatTranslation queue = new(clock.Read);
        List<string> sent = new();
        queue.Configure((text, _) =>
        {
            sent.Add(text);
            return Task.FromResult("译文");
        }, false);
        for (int i = 1; i <= 20; i++)
        {
            queue.Enqueue(Line(i, $"消息{i}"));
        }

        await queue.TickAsync(_ => true);
        clock.Advance(999);
        await queue.TickAsync(_ => true);
        Assert.Equal(["消息18"], sent);
        clock.Advance(1);
        await queue.TickAsync(_ => true);
        clock.Advance(1_000);
        await queue.TickAsync(_ => true);
        clock.Advance(1_000);
        await queue.TickAsync(_ => true);
        Assert.Equal(["消息18", "消息19", "消息20"], sent);
    }

    [Fact]
    public async Task CancelDropsPendingRowsAndIsolatesLateRepliesWithTheSameSequence()
    {
        ManualClock clock = new();
        IncomingChatTranslation queue = new(clock.Read);
        TaskCompletionSource<string> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken cancelled = default;
        queue.Configure((_, token) =>
        {
            cancelled = token;
            return response.Task;
        }, false);
        ChatLine oldRoom = Line(1, "old");
        queue.Enqueue(oldRoom);
        queue.Enqueue(Line(2, "waiting"));
        Task oldRequest = queue.TickAsync(_ => true);
        Assert.False(oldRequest.IsCompleted);
        queue.Cancel();
        Assert.True(cancelled.IsCancellationRequested);
        clock.Advance(1000);
        queue.Configure((_, _) => Task.FromResult("新房间"), false);
        ChatLine newRoom = Line(1, "new");
        queue.Enqueue(newRoom);
        await queue.TickAsync(_ => true);
        response.SetResult("已过期");
        await oldRequest;
        Assert.Null(oldRoom.Translation);
        Assert.Equal("新房间", newRoom.Translation);
        Assert.False(newRoom.ShowOriginal);
    }

    [Fact]
    public async Task FiltersKeepInFlightResultsWithoutSubmittingHiddenOrTranslatedChat()
    {
        ManualClock clock = new();
        IncomingChatTranslation queue = new(clock.Read);
        TaskCompletionSource<string> reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> sent = new();
        queue.Configure((text, _) =>
        {
            sent.Add(text);
            return reply.Task;
        }, true);
        ChatLine line = Line(1, "hello");
        queue.Enqueue(line);
        HashSet<ChatLine> visible = [line];
        Task pending = queue.TickAsync(visible.Contains);
        visible.Clear();
        queue.OnFilterChanged();
        reply.SetResult("你好");
        await pending;
        Assert.Equal("你好", line.Translation);
        Assert.True(line.ShowOriginal);
        clock.Advance(1000);
        queue.Enqueue(Line(2, "hidden"));
        await queue.TickAsync(_ => false);
        queue.OnFilterChanged();
        queue.Enqueue(line);
        await queue.TickAsync(_ => true);
        Assert.Equal(["hello"], sent);
    }

    [Fact]
    public async Task ReadingPositionIsCheckedAgainBeforeShowingTheTranslatedLine()
    {
        TaskCompletionSource<string> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ChatLine line = Line(1, "hello");
        IncomingChatTranslation queue = new();
        queue.Configure((_, _) => response.Task, false);
        queue.Enqueue(line);
        HashSet<ChatLine> visible = [line];
        Task pending = queue.TickAsync(visible.Contains);
        visible.Clear();
        response.SetResult("你好");
        await pending;
        Assert.Null(line.Translation);
    }

    [Fact]
    public async Task FailuresPauseForOneMinuteWithoutReplayingOrExposingProviderMessages()
    {
        ManualClock clock = new();
        IncomingChatTranslation queue = new(clock.Read);
        List<string> errors = [];
        List<string> sent = new();
        queue.Failed += errors.Add;
        queue.Configure((text, _) =>
        {
            sent.Add(text);
            if (sent.Count == 1)
            {
                throw new InvalidOperationException("private");
            }

            return Task.FromResult("收到");
        }, false);
        queue.Enqueue(Line(1, "first"));
        queue.Enqueue(Line(2, "pending"));
        await queue.TickAsync(_ => true);
        clock.Advance(59_999);
        queue.Enqueue(Line(3, "ignored"));
        await queue.TickAsync(_ => true);
        Assert.DoesNotContain("private", Assert.Single(errors));
        Assert.Equal(["first"], sent);
        clock.Advance(1);
        queue.Enqueue(Line(4, "latest"));
        await queue.TickAsync(_ => true);
        Assert.Equal(["first", "latest"], sent);
    }
}
