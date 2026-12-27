using DanmakuLite.Services.Captions;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class CaptionTranslationQueueTests
{
    [Fact]
    public async Task SlowTranslationKeepsOnlyTheMostRecentThreeWaitingSentences()
    {
        CaptionHistory history = new();
        CaptionTranslationQueue translator = new(history);
        TaskCompletionSource<string> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> requested = [];
        translator.Configure((text, _) =>
        {
            requested.Add(text);
            return text == "1" ? first.Task : Task.FromResult("译文" + text);
        }, keepHistory: true);

        Task batch = translator.EnqueueAsync(history.Report("1", true)!.Value, "1");
        for (int number = 2; number <= 7; number++)
        {
            string text = number.ToString();
            await translator.EnqueueAsync(history.Report(text, true)!.Value, text);
        }

        Assert.Equal(["1"], requested);
        first.SetResult("译文1");
        await batch;
        Assert.Equal(["1", "5", "6", "7"], requested);
        Assert.Equal("译文7", translator.Current);
        Assert.All(history.Lines.Skip(1).Take(3), line => Assert.Null(line.Translation));
    }

    [Fact]
    public async Task IgnoredCancellationCannotOverwriteANewProvider()
    {
        CaptionHistory history = new();
        CaptionTranslationQueue translator = new(history);
        TaskCompletionSource<string> old = new(TaskCreationOptions.RunContinuationsAsynchronously);
        translator.Configure((_, _) => old.Task, keepHistory: true);
        long id = Assert.IsType<long>(history.Report("你好", true));
        Task previous = translator.EnqueueAsync(id, "你好");

        translator.Configure((_, _) => Task.FromResult("Hello"), keepHistory: true);
        await translator.EnqueueAsync(id, "你好");
        old.SetResult("这条回复已经过期");
        await previous;
        Assert.Equal("Hello", translator.Current);
        Assert.Equal("Hello", history.Translation);
        Assert.Null(translator.Error);
    }

    [Fact]
    public async Task FailedRequestBacksOffAndLiveOnlyTranslationExpiresWithoutChangingHistory()
    {
        ManualClock clock = new(5_000);
        CaptionHistory history = new();
        CaptionTranslationQueue translator = new(history, clock.Read);
        int requests = 0;
        translator.Configure((_, _) => ++requests == 1
            ? throw new InvalidOperationException("稍后重试")
            : Task.FromResult("Hello"), keepHistory: false);
        long id = history.Report("你好", true)!.Value;

        await translator.EnqueueAsync(id, "你好");
        Assert.Equal("稍后重试", translator.Error);
        clock.Advance(29_999);
        await translator.EnqueueAsync(id, "你好");
        Assert.Equal(1, requests);
        clock.Advance(1);
        await translator.EnqueueAsync(id, "你好");
        Assert.Null(translator.Error);
        Assert.Equal("Hello", translator.LiveOnly);
        Assert.Null(history.Translation);

        clock.Advance(8_000);
        Assert.Null(translator.LiveOnly);
        Assert.Null(translator.Current);
        Assert.Equal("你好", history.Current);
    }
}
