using DanmakuLite.Services.Ffmpeg;
using DanmakuLite.Services;
using static DanmakuLite.Services.Ffmpeg.FfmpegSource;

namespace DanmakuLite.Tests.Services;

public sealed class FfmpegSetupTests
{
    private const string Executable = @"C:\Tools\ffmpeg.exe";

    [Theory]
    [InlineData(null)]
    [InlineData(Executable)]
    public async Task ExistingExecutableNeedsNoConfirmationOrInstallation(string? preferred)
    {
        List<string?> lookups = [];
        var setup = new FfmpegSetup(path =>
        {
            lookups.Add(path);
            return Executable;
        }, _ => true, (_, _) => throw new NotSupportedException());
        var result = await setup.EnsureAsync(preferred, (_, _) => throw new NotSupportedException(),
            _ => throw new NotSupportedException(), default);
        Assert.Equal(preferred, Assert.Single(lookups));
        Assert.Equal(Executable, result);
    }

    [Fact]
    public async Task InvalidManualPathNeverFallsBackToAnotherExecutableOrInstaller()
    {
        var setup = new FfmpegSetup(path => path == null ? Executable : null, _ => true,
            (_, _) => throw new NotSupportedException());
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.EnsureAsync(@"C:\旧版\ffmpeg.exe",
            (_, _) => throw new NotSupportedException(), _ => throw new NotSupportedException(), default));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task FirstAvailableSourceStartsOnlyAfterConsentAndSuccessIsRechecked(bool winGet, bool chocolatey)
    {
        var expected = winGet ? WinGet : chocolatey ? Chocolatey : Portable;
        var calls = new List<(string, FfmpegSource)>();
        List<string?> lookups = [];
        List<string?> errors = [];
        string? installed = null;
        var setup = new FfmpegSetup(path =>
        {
            lookups.Add(path);
            return installed;
        }, source => source switch { WinGet => winGet, Chocolatey => chocolatey, _ => false }, (source, _) =>
        {
            calls.Add(("install", source));
            installed = Executable;
            return Task.CompletedTask;
        });
        var result = await setup.EnsureAsync(null, (source, error) =>
        {
            errors.Add(error);
            calls.Add(("confirm", source));
            return true;
        }, source => calls.Add(("started", source)), default);
        Assert.Equal(Executable, result);
        Assert.Collection(lookups, Assert.Null, Assert.Null);
        Assert.Null(Assert.Single(errors));
        Assert.Equal([("confirm", expected), ("started", expected), ("install", expected)], calls);
    }

    [Fact]
    public async Task InstallerFailureAndFailedRecheckEachRequireFreshConsentWithTheLatestError()
    {
        string? installed = null;
        var failure = new InvalidOperationException("模拟包管理器错误");
        var prompts = new List<(FfmpegSource Source, string? Error)>();
        var started = new List<FfmpegSource>();
        var setup = new FfmpegSetup(_ => installed, _ => true, (source, _) =>
        {
            if (source == WinGet) return Task.FromException(failure);
            // Chocolatey 返回成功，但复检时仍未找到文件。
            if (source == Portable) installed = Executable;
            return Task.CompletedTask;
        });
        var result = await setup.EnsureAsync(null, (source, error) =>
        {
            prompts.Add((source, error));
            return true;
        }, started.Add, default);
        Assert.Equal(Executable, result);
        Assert.Equal([WinGet, Chocolatey, Portable], prompts.Select(prompt => prompt.Source));
        Assert.Equal([WinGet, Chocolatey, Portable], started);
        Assert.Null(prompts[0].Error);
        Assert.Contains(failure.Message, prompts[1].Error);
        Assert.False(string.IsNullOrWhiteSpace(prompts[2].Error));
        Assert.NotEqual(prompts[1].Error, prompts[2].Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DecliningInitialOrFallbackPromptEndsTheAttempt(bool declineFirst)
    {
        var prompts = new List<FfmpegSource>();
        var started = new List<FfmpegSource>();
        var installed = new List<FfmpegSource>();
        var setup = new FfmpegSetup(_ => null, _ => true, (source, _) =>
        {
            installed.Add(source);
            throw new InvalidOperationException();
        });
        var result = await setup.EnsureAsync(null, (source, _) =>
        {
            prompts.Add(source);
            return !declineFirst && source == WinGet;
        }, started.Add, default);
        Assert.Null(result);
        FfmpegSource[] expected = declineFirst ? [WinGet] : [WinGet, Chocolatey];
        Assert.Equal(expected, prompts);
        Assert.Equal(expected.SkipLast(1), started);
        Assert.Equal(started, installed);
    }

    [Fact]
    public async Task ExhaustedSourcesReportFailure()
    {
        var attempts = new List<FfmpegSource>();
        var setup = new FfmpegSetup(_ => null, _ => true, (source, _) =>
        {
            attempts.Add(source);
            throw new InvalidOperationException();
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.EnsureAsync(null, (_, _) => true, _ => { }, default));
        Assert.Equal([WinGet, Chocolatey, Portable], attempts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationStopsFurtherPromptsAndInstalls(bool beforeStart)
    {
        using var stop = new CancellationTokenSource();
        Action cancel = stop.Cancel;
        if (beforeStart) cancel();
        var prompts = new List<FfmpegSource>();
        var started = new List<FfmpegSource>();
        var setup = new FfmpegSetup(_ => null, _ => true, (_, ct) =>
        {
            cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => setup.EnsureAsync(null, (source, _) =>
        {
            prompts.Add(source);
            return true;
        }, started.Add, stop.Token));
        FfmpegSource[] expected = beforeStart ? [] : [WinGet];
        Assert.Equal(expected, prompts);
        Assert.Equal(prompts, started);
    }

    [Fact]
    public async Task CancellationDuringConfirmationPreventsStartingTheInstaller()
    {
        using var stop = new CancellationTokenSource();
        Action cancel = stop.Cancel;
        var setup = new FfmpegSetup(_ => null, _ => true, (_, _) => throw new NotSupportedException());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => setup.EnsureAsync(null, (_, _) =>
        {
            cancel();
            return true;
        }, _ => throw new NotSupportedException(), stop.Token));
    }
}
