using DanmakuLite.Services.Captions;
using System.IO;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class SpeechControllerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyFinalSpeechIsTranslatedAndReviewPairsItWithItsOwnText(bool keepHistory)
    {
        Action<string, bool> emit = null!;
        var controller = new SpeechController(() => true, (_, _) => Task.CompletedTask, (_, report, ct) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, ct);
        });
        var calls = new List<string>();
        controller.ConfigureTranslation((line, _) =>
        {
            calls.Add(line);
            return Task.FromResult(line + "的翻译");
        }, keepHistory);
        var stream = controller.ListenAsync(10);
        async Task Report(string line, bool final)
        {
            var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Updated() { if (controller.Caption == line) received.TrySetResult(); }
            controller.Changed += Updated;
            try
            {
                emit(line, final);
                await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally { controller.Changed -= Updated; }
        }
        await Report("部分", false);
        Assert.Empty(calls);
        await Report("第一句", true);
        await Report("第二句", true);
        Assert.Equal(["第一句", "第二句"], calls);
        Assert.Equal("第二句的翻译", controller.Translation);
        Assert.Equal(keepHistory ? null : "第二句的翻译", controller.LiveOnlyTranslation);
        Assert.All(controller.CaptionLines, line => Assert.Equal(keepHistory ? line.Text + "的翻译" : null, line.Translation));
        controller.ScrollCaptions(1);
        Assert.Null(controller.LiveOnlyTranslation);
        Assert.Equal("第一句", controller.TranslationOriginal);
        Assert.Equal(keepHistory ? "第一句的翻译" : null, controller.Translation);
        controller.ConfigureTranslation(null);
        Assert.Null(controller.Translation);
        controller.ResumeCaptions();
        Assert.Null(controller.LiveOnlyTranslation);
        Assert.All(controller.CaptionLines, line => Assert.Null(line.Translation));
        controller.Stop();
        await stream;
        Assert.Empty(controller.CaptionLines);
    }

    [Fact]
    public async Task ADelayedLiveOnlyTranslationCannotAttachToALaterIdenticalSentence()
    {
        Action<string, bool> emit = null!;
        var controller = new SpeechController(() => true, (_, _) => Task.CompletedTask, (_, report, ct) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, ct);
        });
        var first = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var updates = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        controller.ConfigureTranslation((_, _) =>
        {
            if (++calls == 1) return first.Task;
            secondRequested.TrySetResult();
            return second.Task;
        }, keepHistory: false);
        controller.Changed += () => updates.TrySetResult();
        var stream = controller.ListenAsync(12);
        try
        {
            for (int i = 0; i < 2; i++)
            {
                updates = new(TaskCreationOptions.RunContinuationsAsynchronously);
                emit("早上好", true);
                await updates.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            first.SetResult("Morning");
            await secondRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(controller.LiveOnlyTranslation);
            updates = new(TaskCreationOptions.RunContinuationsAsynchronously);
            second.SetResult("Good morning");
            await updates.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal("Good morning", controller.LiveOnlyTranslation);
            updates = new(TaskCreationOptions.RunContinuationsAsynchronously);
            emit("早上好", false);
            await updates.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(controller.LiveOnlyTranslation);
            Assert.All(controller.CaptionLines, line => Assert.Null(line.Translation));
        }
        finally
        {
            controller.Stop();
            await stream.WaitAsync(TimeSpan.FromSeconds(5));
        }
        Assert.Null(controller.LiveOnlyTranslation);
        Assert.Empty(controller.CaptionLines);
    }

    [Fact]
    public async Task DisablingTranslationCancelsPendingRequestsAndKeepsRecognitionRunning()
    {
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var controller = new SpeechController(() => true, (_, _) => Task.CompletedTask, (_, report, ct) =>
        {
            report("已识别的字幕", true);
            return Task.Delay(Timeout.Infinite, ct);
        });
        controller.ConfigureTranslation(async (_, ct) =>
        {
            started.TrySetResult(ct);
            await Task.Delay(Timeout.Infinite, ct);
            return "已取消";
        });
        var listening = controller.ListenAsync(42);
        var pending = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        controller.ConfigureTranslation(null);
        Assert.True(pending.IsCancellationRequested);
        Assert.Null(controller.Translation);
        Assert.Equal("已识别的字幕", controller.Caption);
        controller.Stop();
        await listening;
    }

    [Fact]
    public async Task DownloadIsExplicitSingleAndCanBeCancelledAndRetried()
    {
        var calls = 0;
        var speech = new SpeechController(() => false, async (_, token) =>
        {
            if (++calls == 1) await Task.Delay(Timeout.Infinite, token);
        }, (_, _, _) => throw new InvalidOperationException());
        Assert.False(speech.Installed);
        Assert.Equal(0, calls);
        var initial = speech.InstallAsync();
        Assert.True(speech.Installing);
        await speech.InstallAsync();
        Assert.Equal(1, calls);
        speech.CancelDownload();
        await initial.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(speech.Installed);
        Assert.False(speech.Installing);
        Assert.Null(speech.Error);
        await speech.InstallAsync();
        Assert.True(speech.Installed);
        Assert.Equal(100, speech.Percent);
        Assert.False(speech.Listening);
    }

    [Fact]
    public async Task DownloadFailureStaysInSettingsWithoutStartingCaptions()
    {
        var speech = new SpeechController(() => false,
            (_, _) => Task.FromException(new InvalidOperationException("下载失败")),
            (_, _, _) => throw new InvalidOperationException());
        await speech.InstallAsync();
        await speech.ListenAsync(42);
        Assert.Equal("下载失败", speech.Error);
        Assert.False(speech.Listening);
        Assert.False(speech.StreamError);
    }

    [Fact]
    public async Task SwitchingRoomsIgnoresOldCallbacksAndPreservesNewStream()
    {
        var tasks = new Dictionary<long, TaskCompletionSource>();
        var callbacks = new Dictionary<long, Action<string, bool>>();
        var tokens = new Dictionary<long, CancellationToken>();
        var speech = new SpeechController(() => true, (_, _) => Task.CompletedTask, (room, report, ct) =>
        {
            tasks[room] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            tokens[room] = ct;
            callbacks[room] = report;
            return tasks[room].Task;
        });
        var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        speech.Changed += () =>
        {
            if (speech.Caption == "第二个房间") received.TrySetResult();
        };
        var first = speech.ListenAsync(12);
        speech.Stop();
        Assert.True(tokens[12].IsCancellationRequested);
        var second = speech.ListenAsync(34);
        callbacks[12]("过期字幕", true);
        callbacks[34]("第二个房间", false);
        await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        tasks[12].SetException(new IOException());
        await first;
        Assert.True(speech.Listening);
        Assert.Null(speech.Error);
        Assert.Equal("第二个房间", speech.Caption);
        speech.Stop();
        tasks[34].SetResult();
        await second;
        Assert.Empty(speech.Caption);
        Assert.False(speech.Listening);
        Assert.False(speech.StreamError);
    }

    [Fact]
    public async Task ReviewingDoesNotStopRecognitionAndStoppingClearsTheHistory()
    {
        Action<string, bool> report = null!;
        var speech = new SpeechController(() => true, (_, _) => Task.CompletedTask, (_, receive, ct) =>
        {
            report = receive;
            return Task.Delay(Timeout.Infinite, ct);
        });
        async Task SendAsync(string text, bool final)
        {
            var updated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Reported() => updated.TrySetResult();
            speech.Changed += Reported;
            try
            {
                report(text, final);
                await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally { speech.Changed -= Reported; }
        }

        var stream = speech.ListenAsync(11);
        await SendAsync("第一句", true);
        await SendAsync("第二", false);
        await SendAsync("第二句", true);
        speech.ScrollCaptions(1);
        Assert.Equal("第一句", speech.Caption);
        await SendAsync("新的一句", false);
        Assert.True(speech.Listening);
        Assert.Equal("第一句", speech.Caption);
        Assert.Equal(2, speech.CaptionsBehind);
        speech.ScrollCaptions(-1);
        Assert.Equal("第二句", speech.Caption);
        speech.ResumeCaptions();
        Assert.Equal("新的一句", speech.Caption);
        speech.ScrollCaptions(10);
        Assert.Equal("第一句", speech.Caption);
        speech.Stop();
        await stream.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(speech.Caption);
        Assert.Equal(0, speech.CaptionsBehind);
        stream = speech.ListenAsync(22);
        await SendAsync("另一个房间", true);
        speech.ScrollCaptions(1);
        Assert.Equal("另一个房间", speech.Caption);
        Assert.Equal(0, speech.CaptionsBehind);
        speech.Stop();
        await stream.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task InvalidModelReturnsToInstallActionAfterStreamFailure()
    {
        bool ready = true;
        var speech = new SpeechController(() => ready, (_, _) => Task.CompletedTask, (_, _, _) =>
        {
            ready = false;
            throw new InvalidOperationException("需要重新安装");
        });
        await speech.ListenAsync(99);
        Assert.False(speech.Installed);
        Assert.True(speech.StreamError);
        Assert.Equal("需要重新安装", speech.Error);
        speech.Stop();
        Assert.Null(speech.Error);
    }
}
