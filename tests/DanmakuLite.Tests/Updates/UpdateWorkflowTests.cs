using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class UpdateWorkflowTests
{
    [Fact]
    public async Task BackgroundChecksOnlyAdvertiseTheNewestKnownRelease()
    {
        using SignedManifest fixture = new();
        UpdateRelease latest = fixture.Release("0.3.0");
        UpdateRelease older = fixture.Release("0.2.9");
        int checks = 0;
        List<UpdateRelease> downloads = [];
        List<(string Path, UpdateRelease Release)> installations = [];
        UpdateWorkflow workflow = new(
            (_, _) => Task.FromResult<UpdateRelease?>(++checks == 1 ? latest : older),
            (release, _) =>
            {
                downloads.Add(release);
                return Task.FromResult("offline");
            },
            (path, release) =>
            {
                installations.Add((path, release));
                return "忙碌中";
            });

        await workflow.RunAsync(false, false, default);
        Assert.Equal(0, checks);
        await workflow.RunAsync(false, true, default);
        await workflow.RunAsync(false, true, default);
        Assert.Equal(latest.Version, workflow.Version);
        Assert.Empty(downloads);
        await workflow.RunAsync(true, false, default);
        Assert.Equal(2, checks);
        Assert.Same(latest, Assert.Single(downloads));
        (string Path, UpdateRelease Release) installed = Assert.Single(installations);
        Assert.Equal("offline", installed.Path);
        Assert.Same(latest, installed.Release);
        Assert.Equal("忙碌中", workflow.Status);
        Assert.Equal(latest.Version, workflow.Version);
    }

    [Fact]
    public async Task RepeatedChecksCoalesceAndCancellationCannotLaunchALateDownload()
    {
        using SignedManifest fixture = new();
        using CancellationTokenSource stop = new();
        TaskCompletionSource<string> package = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int downloads = 0;
        int renders = 0;
        bool launched = false;
        UpdateRelease latest = fixture.Release();
        UpdateWorkflow workflow = new(
            (_, _) => Task.FromResult<UpdateRelease?>(latest),
            (_, _) =>
            {
                downloads++;
                return package.Task;
            },
            (_, _) =>
            {
                launched = true;
                return null;
            });
        workflow.Changed += () => renders++;

        await workflow.RunAsync(true, false, stop.Token);
        Assert.Equal(0, downloads);
        Task first = workflow.RunAsync(true, false, stop.Token);
        Assert.True(workflow.Downloading);
        await workflow.RunAsync(true, false, stop.Token);
        Assert.Equal(1, downloads);
        stop.Cancel();
        package.SetResult("offline");
        await first;

        Assert.False(launched);
        Assert.False(workflow.Busy);
        Assert.Equal(3, renders);
    }

    [Fact]
    public async Task ManualCheckReportsErrorsAndReturnsToIdle()
    {
        UpdateWorkflow workflow = new(
            (_, _) => throw new InvalidOperationException("暂时不可用"),
            (_, _) => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException());

        await workflow.RunAsync(false, true, default);
        Assert.Null(workflow.Status);
        await workflow.RunAsync(true, true, default);
        Assert.Equal("暂时不可用", workflow.Status);
        Assert.False(workflow.Busy);
        Assert.Null(workflow.Version);
    }
}
