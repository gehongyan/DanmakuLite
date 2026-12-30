using System.IO;
using System.Net;
using System.Net.Http;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class UpdateSourceWorkflowTests
{
    private const string GitHub = "github.com";
    private const string Domestic = "gexiaohe.oss-cn-beijing.aliyuncs.com";
    private const string NewVersion = "65535.1.0";

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FailedCheckOnlyOffersTheAlternativeUntilAccepted(bool manual, bool domestic)
    {
        using ChannelManifest manifest = new(NewVersion);
        UpdateHandler handler = new(index => index == 0
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Reply(manifest.Bytes));
        using UpdateClient client = new(handler, manifest.Key);
        UpdateSource initial = domestic ? UpdateSource.Domestic : UpdateSource.GitHub;
        UpdateSource other = initial.Alternative();
        UpdateWorkflow workflow = CheckOnly(client.CheckAsync, initial);
        List<UpdateSource> saved = [];
        List<string> notifications = [];
        workflow.SourceChanged += saved.Add;
        workflow.BackgroundCheckFailed += notifications.Add;
        await workflow.RunAsync(manual, true, default);
        Assert.Equal(domestic ? Domestic : GitHub, Assert.Single(handler.Requests).Host);
        Assert.Equal(initial, workflow.Source);
        Assert.Empty(saved);
        Assert.Contains(initial.DisplayName(), workflow.Status);
        Assert.Contains("503", workflow.Status);
        Assert.Contains(other.DisplayName(), workflow.RetryQuestion);
        Assert.Equal(manual ? 0 : 1, notifications.Count);
        await workflow.RetryAsync(default);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(domestic ? GitHub : Domestic, handler.Requests[1].Host);
        Assert.Equal(other, Assert.Single(saved));
        Assert.Equal(other, workflow.Source);
        Assert.Null(workflow.RetryQuestion);
        Assert.Equal(NewVersion, workflow.Version?.ToString());

        await workflow.RetryAsync(default);
        Assert.Equal(2, handler.Requests.Count);
        await workflow.RunAsync(false, true, default);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(handler.Requests[1], handler.Requests[2]);
    }

    [Fact]
    public async Task DeclineAndManualSourceSelectionNeverStartNetworkRequests()
    {
        using ChannelManifest manifest = new(NewVersion);
        UpdateHandler handler = new(new StringContent("{}"), new ByteArrayContent(manifest.Bytes));
        using UpdateClient client = new(handler, manifest.Key);
        UpdateWorkflow workflow = CheckOnly(client.CheckAsync);
        List<UpdateSource> saved = [];
        workflow.SourceChanged += saved.Add;
        await workflow.RunAsync(false, false, default);
        await workflow.RetryAsync(default);
        Assert.Empty(handler.Requests);

        await workflow.RunAsync(true, false, default);
        Assert.Contains("国内镜像", workflow.RetryQuestion);
        workflow.DismissRetry();
        await workflow.RetryAsync(default);
        Assert.Null(workflow.RetryQuestion);
        Assert.Empty(saved);
        Assert.Equal(GitHub, Assert.Single(handler.Requests).Host);
        Assert.Equal(UpdateSource.GitHub, workflow.Source);

        workflow.SelectSource(UpdateSource.Domestic);
        workflow.SelectSource(UpdateSource.Domestic);
        workflow.SelectSource((UpdateSource)99);
        Assert.Equal(UpdateSource.Domestic, Assert.Single(saved));
        Assert.Null(workflow.Status);
        Assert.Single(handler.Requests);
        await workflow.RunAsync(true, false, default);
        Assert.Equal(Domestic, handler.Requests[1].Host);
        Assert.NotNull(workflow.Version);
        workflow.SelectSource(UpdateSource.GitHub);
        Assert.Null(workflow.Version);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal([UpdateSource.Domestic, UpdateSource.GitHub], saved);
    }

    [Fact]
    public async Task FailureOfBothSourcesRetainsTheOriginalAndDoesNotBounceBack()
    {
        using ChannelManifest signed = new(NewVersion);
        using ChannelManifest otherPublisher = new(NewVersion);
        UpdateHandler handler = new(new StringContent("{}"), new ByteArrayContent(otherPublisher.Bytes));
        using UpdateClient client = new(handler, signed.Key);
        UpdateWorkflow workflow = CheckOnly(client.CheckAsync, UpdateSource.Domestic);
        workflow.SourceChanged += _ => throw new Xunit.Sdk.XunitException("不应保存新来源");
        await workflow.RunAsync(true, false, default);
        Assert.NotNull(workflow.RetryQuestion);
        await workflow.RetryAsync(default);
        Assert.Null(workflow.RetryQuestion);
        Assert.Null(workflow.Version);
        Assert.Equal(UpdateSource.Domestic, workflow.Source);
        Assert.Contains("签名", workflow.Status);
        Assert.Contains("GitHub", workflow.Status);
        Assert.Contains("国内镜像", workflow.Status);
        await workflow.RetryAsync(default);
        Assert.Equal([Domestic, GitHub], handler.Requests.Select(uri => uri.Host));
    }

    [Fact]
    public async Task ValidCurrentVersionIsSuccessWithoutProbingAnotherServer()
    {
        using ChannelManifest signed = new(AppVersion.Current.ToString(), from: "0.0.0");
        UpdateHandler handler = new(new ByteArrayContent(signed.Bytes), new StringContent("bad"),
            new ByteArrayContent(signed.Bytes));
        using UpdateClient client = new(handler, signed.Key);
        UpdateWorkflow workflow = CheckOnly(client.CheckAsync);
        await workflow.RunAsync(true, false, default);
        Assert.Equal("当前已是最新版本", workflow.Status);
        Assert.Null(workflow.RetryQuestion);
        Assert.Equal(GitHub, Assert.Single(handler.Requests).Host);
        await workflow.RunAsync(true, false, default);
        await workflow.RetryAsync(default);
        Assert.Equal(UpdateSource.Domestic, workflow.Source);
        Assert.Equal("当前已是最新版本", workflow.Status);
        Assert.Equal([GitHub, GitHub, Domestic], handler.Requests.Select(uri => uri.Host));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DownloadRetryRechecksAndInstallsOnlyFromConsentedSource(bool switching, bool domestic)
    {
        using DeltaWorkspace work = new();
        using ChannelManifest manifest = new(NewVersion);
        UpdateHandler handler = new(new ByteArrayContent(manifest.Bytes), new StringContent("bad"),
            new ByteArrayContent(manifest.Bytes), new ByteArrayContent(new byte[1024]));
        using UpdateClient client = new(handler, manifest.Key, work.Cache);
        UpdateSource source = domestic ? UpdateSource.Domestic : UpdateSource.GitHub;
        UpdateChannel channel = switching ? UpdateChannel.AvaloniaStandalone : UpdateChannel.Current;
        List<string> prompts = [];
        List<UpdateSource> saved = [];
        int launches = 0;
        UpdateWorkflow workflow = new(client.CheckAsync, client.PrepareAsync, (prepared, release, isSwitch) =>
        {
            Assert.Equal(source.Alternative(), Assert.Single(saved));
            Assert.Equal(switching, isSwitch);
            Assert.Equal(channel, release.Channel);
            Assert.Equal(release.FileName, Path.GetFileName(prepared.Path));
            launches++;
            return null;
        }, prompt =>
        {
            prompts.Add(prompt);
            return Task.FromResult(true);
        }, _ => true, source);
        workflow.SourceChanged += saved.Add;

        if (!switching)
        {
            await workflow.RunAsync(false, true, default);
        }
        await workflow.RunAsync(true, false, default, switching ? channel : null);
        Assert.Equal(0, launches);
        Assert.Empty(saved);
        Assert.Contains(source.DisplayName(), Assert.Single(prompts));
        Assert.Contains(source.Alternative().DisplayName(), workflow.RetryQuestion);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request => Assert.Equal(domestic ? Domestic : GitHub, request.Host));
        await workflow.RetryAsync(default);
        Assert.Equal(4, handler.Requests.Count);
        Assert.All(handler.Requests.Skip(2), request => Assert.Equal(domestic ? GitHub : Domestic, request.Host));
        Assert.EndsWith("/latest.json", handler.Requests[2].AbsolutePath);
        Assert.EndsWith("/" + manifest.Read(channel).FileName, handler.Requests[3].AbsolutePath);
        Assert.Equal(2, prompts.Count);
        Assert.Contains(source.Alternative().DisplayName(), prompts[1]);
        Assert.Equal(1, launches);
        Assert.Null(workflow.RetryQuestion);
    }

    [Theory]
    [InlineData("older")]
    [InlineData("missing")]
    [InlineData("changed")]
    [InlineData("wrong-channel")]
    [InlineData("declined")]
    [InlineData("both-fail")]
    public async Task UnsuccessfulDownloadRetryDoesNotRememberSourceOrInstall(string scenario)
    {
        using ChannelManifest signed = new(NewVersion);
        using ChannelManifest older = new("65535.0.1");
        using ChannelManifest changed = new(NewVersion, full: [1, 2, 3]);
        UpdateRelease release = signed.Read();
        int attempts = 0;
        int prompts = 0;
        UpdateWorkflow workflow = new((source, _, _) =>
        {
            UpdateRelease? result = source == UpdateSource.GitHub ? release : scenario switch
            {
                "older" => older.Read(),
                "missing" => null,
                "changed" => changed.Read(),
                "wrong-channel" => signed.Read(UpdateChannel.AvaloniaStandalone),
                _ => signed.Read()
            };
            return Task.FromResult(result);
        }, (_, _, _, _, _) =>
        {
            attempts++;
            throw new UpdateSourceException("下载失败");
        }, (_, _, _) => throw new Xunit.Sdk.XunitException("不应安装"), _ =>
        {
            prompts++;
            return Task.FromResult(prompts == 1 || scenario != "declined");
        });

        await workflow.RunAsync(true, false, default);
        await workflow.RunAsync(true, false, default);
        Assert.NotNull(workflow.RetryQuestion);
        await workflow.RetryAsync(default);
        Assert.Null(workflow.RetryQuestion);
        Assert.Equal(UpdateSource.GitHub, workflow.Source);
        Assert.Equal(scenario == "both-fail" ? 2 : 1, attempts);
        Assert.Equal(scenario is "declined" or "both-fail" ? 2 : 1, prompts);
        Assert.Equal(release.Version, workflow.Version);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecheckingAnAdvertisedVersionRequiresTheSameSignedTarget(bool incompatible)
    {
        using ChannelManifest latest = new(NewVersion);
        using ChannelManifest changed = new(NewVersion, full: [1, 2, 3]);
        int checks = 0;
        UpdateWorkflow workflow = CheckOnly((_, _, _) => ++checks switch
        {
            1 => Task.FromResult<UpdateRelease?>(latest.Read()),
            2 => throw new UpdateSourceException("更新源不可用"),
            _ => Task.FromResult<UpdateRelease?>(incompatible ? changed.Read() : latest.Read())
        });

        await workflow.RunAsync(false, true, default);
        await workflow.RunAsync(false, true, default);
        Assert.Contains("检查更新", workflow.RetryQuestion);
        await workflow.RetryAsync(default);
        Assert.Equal(3, checks);
        Assert.Equal(incompatible ? UpdateSource.GitHub : UpdateSource.Domestic, workflow.Source);
        Assert.Equal(NewVersion, workflow.Version?.ToString());
    }

    [Fact]
    public async Task ChannelUnavailableOnOneSourceCanBeRetriedWithoutLosingTheRequestedChannel()
    {
        using ChannelManifest signed = new(AppVersion.Current.ToString(), from: "0.0.0");
        UpdateChannel target = UpdateChannel.AvaloniaStandalone;
        List<UpdateSource> checks = [];
        List<UpdateChannel> installed = [];
        UpdateWorkflow workflow = new((source, channel, _) =>
        {
            Assert.Same(target, channel);
            checks.Add(source);
            return Task.FromResult(source == UpdateSource.GitHub ? null : signed.Read(channel));
        }, (source, release, artifact, _, _) =>
        {
            Assert.Equal(UpdateSource.Domestic, source);
            Assert.Same(release.Installer, artifact);
            return Task.FromResult(new PreparedUpdate("offline", Stream.Null));
        }, (_, release, switching) =>
        {
            Assert.True(switching);
            installed.Add(release.Channel);
            return null;
        }, _ => Task.FromResult(true));

        await workflow.RunAsync(true, false, default, target);
        Assert.Equal([UpdateSource.GitHub], checks);
        Assert.Contains(target.Name, workflow.RetryQuestion);
        Assert.Empty(installed);
        await workflow.RetryAsync(default);
        Assert.Equal([UpdateSource.GitHub, UpdateSource.Domestic], checks);
        Assert.Same(target, Assert.Single(installed));
        Assert.Equal(UpdateSource.Domestic, workflow.Source);
    }

    [Fact]
    public async Task RetryIsSingleFlightAndClosingCannotCommitALateResult()
    {
        using CancellationTokenSource lifetime = new();
        TaskCompletionSource<UpdateRelease?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int checks = 0;
        UpdateWorkflow workflow = CheckOnly((_, _, _) =>
            ++checks == 1 ? throw new UpdateSourceException("超时") : result.Task);
        await workflow.RunAsync(true, false, lifetime.Token);
        await workflow.RetryAsync(new CancellationToken(true));
        Assert.Equal(1, checks);
        Task pending = workflow.RetryAsync(lifetime.Token);
        Assert.True(workflow.Busy);
        workflow.SelectSource(UpdateSource.Domestic);
        await workflow.RetryAsync(lifetime.Token);
        await workflow.RunAsync(true, false, lifetime.Token);
        lifetime.Cancel();
        result.SetResult(null);
        await pending;
        Assert.Equal(2, checks);
        Assert.False(workflow.Busy);
        Assert.Equal(UpdateSource.GitHub, workflow.Source);
        Assert.Null(workflow.RetryQuestion);
    }

    [Fact]
    public async Task LocalFailureNeverAsksToSwitch()
    {
        using ChannelManifest signed = new(NewVersion);
        UpdateWorkflow workflow = new((_, _, _) => Task.FromResult<UpdateRelease?>(signed.Read()),
            (_, _, _, _, _) => throw new IOException("disk full"),
            (_, _, _) => throw new InvalidOperationException(), _ => Task.FromResult(true));
        await workflow.RunAsync(true, false, default);
        await workflow.RunAsync(true, false, default);
        Assert.Null(workflow.RetryQuestion);
        Assert.Contains("权限", workflow.Status);
    }

    private static UpdateWorkflow CheckOnly(
        Func<UpdateSource, UpdateChannel?, CancellationToken, Task<UpdateRelease?>> check,
        UpdateSource source = UpdateSource.GitHub) =>
        new(check, (_, _, _, _, _) => throw new Xunit.Sdk.XunitException("不应下载"),
            (_, _, _) => throw new Xunit.Sdk.XunitException("不应安装"),
            _ => throw new Xunit.Sdk.XunitException("不应提示安装"), initialSource: source);

    private static HttpResponseMessage Reply(byte[] payload) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
}
