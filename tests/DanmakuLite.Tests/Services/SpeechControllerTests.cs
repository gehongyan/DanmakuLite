using System.IO;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Tests.Services;

public sealed class SpeechControllerTests
{
    private static async Task WaitForChangeAsync(
        SpeechController controller,
        Action update,
        Func<bool>? expected = null)
    {
        TaskCompletionSource received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged()
        {
            if (expected?.Invoke() != false)
            {
                received.TrySetResult();
            }
        }

        controller.Changed += OnChanged;
        try
        {
            update();
            await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            controller.Changed -= OnChanged;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyFinalSpeechIsTranslatedAndReviewPairsItWithItsOwnText(bool keepHistory)
    {
        Action<string, bool>? emit = null;
        SpeechController controller = new(() => true, (_, _) => Task.CompletedTask, (_, report, ct) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, ct);
        });
        List<string> calls = new();
        controller.ConfigureTranslation((line, _) =>
        {
            calls.Add(line);
            return Task.FromResult(line + "的翻译");
        }, keepHistory);
        Task stream = controller.ListenAsync(10);
        Assert.NotNull(emit);
        Task ReportAsync(string line, bool final) =>
            WaitForChangeAsync(controller, () => emit(line, final), () => controller.Caption == line);

        await ReportAsync("部分", false);
        Assert.Empty(calls);
        await ReportAsync("第一句", true);
        await ReportAsync("第二句", true);
        Assert.Equal(["第一句", "第二句"], calls);
        Assert.Equal("第二句的翻译", controller.Translation);
        Assert.Equal(keepHistory ? null : "第二句的翻译", controller.LiveOnlyTranslation);
        Assert.All(controller.CaptionLines, line => Assert.Equal(keepHistory
            ? line.Text + "的翻译"
            : null, line.Translation));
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
        Action<string, bool>? emit = null;
        SpeechController controller = new(() => true, (_, _) => Task.CompletedTask, (_, report, ct) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, ct);
        });
        TaskCompletionSource<string> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<string> second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource secondRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        controller.ConfigureTranslation((_, _) =>
        {
            if (++calls == 1)
            {
                return first.Task;
            }

            secondRequested.TrySetResult();
            return second.Task;
        }, keepHistory: false);
        Task stream = controller.ListenAsync(12);
        try
        {
            Assert.NotNull(emit);
            for (int i = 0; i < 2; i++)
            {
                await WaitForChangeAsync(controller, () => emit("早上好", true));
            }
            first.SetResult("Morning");
            await secondRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(controller.LiveOnlyTranslation);
            await WaitForChangeAsync(controller, () => second.SetResult("Good morning"));
            Assert.Equal("Good morning", controller.LiveOnlyTranslation);
            await WaitForChangeAsync(controller, () => emit("早上好", false));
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
        TaskCompletionSource<CancellationToken> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        SpeechController controller = new(() => true, (_, _) => Task.CompletedTask, (_, report, ct) =>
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
        Task listening = controller.ListenAsync(42);
        CancellationToken pending = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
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
        int calls = 0;
        SpeechController speech = new(() => false, async (_, token) =>
        {
            if (++calls == 1)
            {
                await Task.Delay(Timeout.Infinite, token);
            }
        }, (_, _, _) => throw new InvalidOperationException());
        Assert.False(speech.Installed);
        Assert.Equal(0, calls);
        Task initial = speech.InstallAsync();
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
        SpeechController speech = new(() => false,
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
        Dictionary<long, TaskCompletionSource> tasks = new();
        Dictionary<long, Action<string, bool>> callbacks = new();
        Dictionary<long, CancellationToken> tokens = new();
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (room, report, ct) =>
        {
            tasks[room] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            tokens[room] = ct;
            callbacks[room] = report;
            return tasks[room].Task;
        });
        TaskCompletionSource received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        speech.Changed += () =>
        {
            if (speech.Caption == "第二个房间")
            {
                received.TrySetResult();
            }
        };
        Task first = speech.ListenAsync(12);
        speech.Stop();
        Assert.True(tokens[12].IsCancellationRequested);
        Task second = speech.ListenAsync(34);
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
        Action<string, bool>? report = null;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, receive, ct) =>
        {
            report = receive;
            return Task.Delay(Timeout.Infinite, ct);
        });
        async Task SendAsync(string text, bool final)
        {
            TaskCompletionSource updated = new(TaskCreationOptions.RunContinuationsAsynchronously);
            void Reported() => updated.TrySetResult();
            speech.Changed += Reported;
            try
            {
                Assert.NotNull(report);
                report(text, final);
                await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally
            {
                speech.Changed -= Reported;
            }
        }

        Task stream = speech.ListenAsync(11);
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
        SpeechController speech = new(() => ready, (_, _) => Task.CompletedTask, (_, _, _) =>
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
