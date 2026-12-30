using System.IO;
using System.Net;
using System.Net.Http;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class UpdateSourceClientTests
{
    private const string GitHub = "https://github.com/gehongyan/DanmakuLite/releases/";
    private const string Domestic =
        "https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/";
    private const string Version = "65535.1.0";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryChannelUsesOneSourceForManifestAndPackage(bool domestic)
    {
        using ChannelManifest manifest = new(Version);
        UpdateSource source = domestic ? UpdateSource.Domestic : UpdateSource.GitHub;
        string metadata = domestic ? Domestic : GitHub + "latest/download/";
        string files = domestic ? Domestic : $"{GitHub}download/v{Version}/";
        foreach (UpdateChannel channel in UpdateChannel.All)
        {
            using DeltaWorkspace work = new();
            UpdateHandler handler = new(new ByteArrayContent(manifest.Bytes), new ByteArrayContent(new byte[1024]));
            using UpdateClient client = new(handler, manifest.Key, work.Cache);
            UpdateChannel? target = channel == UpdateChannel.Current ? null : channel;
            UpdateRelease release = Assert.IsType<UpdateRelease>(await client.CheckAsync(source, target, default));
            Assert.Equal(channel, release.Channel);
            using PreparedUpdate prepared = await client.PrepareAsync(source, release, release.Installer, _ => { },
                default);

            Assert.Equal(Path.Combine(work.Cache, release.FileName), prepared.Path);
            Assert.Equal([new Uri(metadata + "latest.json"), new Uri(files + release.FileName)], handler.Requests);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BrokenDeltaFallsBackToFullOnTheSameSource(bool domestic)
    {
        using DeltaWorkspace work = new();
        using ChannelManifest manifest = new(Version);
        UpdateRelease release = manifest.Read();
        UpdateArtifact delta = Assert.Single(release.Deltas);
        UpdateHandler handler = new(new ByteArrayContent([0, 0, 0, 0]), new ByteArrayContent(new byte[1024]));
        using UpdateClient client = new(handler, manifest.Key, work.Cache);
        UpdateSource source = domestic ? UpdateSource.Domestic : UpdateSource.GitHub;
        List<string> messages = [];
        using PreparedUpdate prepared = await client.PrepareAsync(source, release, delta, messages.Add, default);
        string root = domestic ? Domestic : $"{GitHub}download/v{Version}/";
        Assert.Equal([new Uri(root + delta.FileName), new Uri(root + release.FileName)], handler.Requests);
        Assert.Equal(release.FileName, Path.GetFileName(prepared.Path));
        Assert.Contains("完整包", Assert.Single(messages));
    }

    [Fact]
    public async Task GitHubCanResolveLatestTagAndFollowASignedAssetLink()
    {
        using ChannelManifest manifest = new(Version);
        string tag = $"/gehongyan/DanmakuLite/releases/download/v{Version}/latest.json";
        const string asset = "https://release-assets.githubusercontent.com/asset/latest.json?token=example";
        UpdateHandler handler = new(index => index switch
        {
            0 => Redirect(tag),
            1 => Redirect(asset),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(manifest.Bytes) }
        });
        using UpdateClient client = new(handler, manifest.Key);
        UpdateRelease release = Assert.IsType<UpdateRelease>(
            await client.CheckAsync(UpdateSource.GitHub, null, default));
        Assert.Equal(Version, release.Version.ToString());
        Assert.Equal([new Uri(GitHub + "latest/download/latest.json"), new Uri("https://github.com" + tag),
            new Uri(asset)], handler.Requests);
    }

    [Theory]
    [InlineData(true, "https://github.com/gehongyan/DanmakuLite/releases/latest/download/latest.json")]
    [InlineData(true, "/elsewhere")]
    [InlineData(false, Domestic + "latest.json")]
    [InlineData(false, "https://github.com.example.org/latest.json")]
    [InlineData(false, "http://github.com/latest.json")]
    [InlineData(false, "https://user@github.com/latest.json")]
    [InlineData(false, "https://github.com:8080/latest.json")]
    public async Task RedirectsCannotBypassSourceSelection(bool domestic, string target)
    {
        UpdateHandler handler = new(_ => Redirect(target));
        using UpdateClient client = new(handler, "unused");
        UpdateSource source = domestic ? UpdateSource.Domestic : UpdateSource.GitHub;
        UpdateSourceException error = await Assert.ThrowsAsync<UpdateSourceException>(
            () => client.CheckAsync(source, null, default));
        Assert.Contains("重定向", error.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task CyclicRedirectsStopOnTheSelectedSource()
    {
        UpdateHandler handler = new(_ => Redirect("/loop"));
        using UpdateClient client = new(handler, "unused");
        await Assert.ThrowsAsync<UpdateSourceException>(() => client.CheckAsync(UpdateSource.GitHub, null, default));
        Assert.Equal(6, handler.Requests.Count);
        Assert.All(handler.Requests, uri => Assert.Equal("github.com", uri.Host));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ManifestTimeoutAndTransportFailureNeverProbeAnotherServer(bool timeout)
    {
        UpdateHandler handler = new(_ => timeout
            ? throw new TaskCanceledException("timeout") : throw new HttpRequestException("offline"));
        using UpdateClient client = new(handler, "unused");
        UpdateSourceException error = await Assert.ThrowsAsync<UpdateSourceException>(
            () => client.CheckAsync(UpdateSource.GitHub, null, default));
        Assert.Contains(timeout ? "超时" : "网络", error.Message);
        Assert.Equal("github.com", Assert.Single(handler.Requests).Host);
    }

    [Fact]
    public async Task PackageTimeoutOffersRetryButExplicitCancellationStopsBeforeDispatch()
    {
        using DeltaWorkspace work = new();
        using ChannelManifest manifest = new(Version);
        UpdateRelease release = manifest.Read();
        UpdateHandler handler = new(_ => throw new TaskCanceledException("timeout"));
        using UpdateClient client = new(handler, manifest.Key, work.Cache);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Download(new CancellationToken(true)));
        Assert.Empty(handler.Requests);
        UpdateSourceException error = await Assert.ThrowsAsync<UpdateSourceException>(() => Download(default));
        Assert.Contains("超时", error.Message);
        Assert.Equal(new Uri(Domestic + release.FileName), Assert.Single(handler.Requests));

        Task<PreparedUpdate> Download(CancellationToken token) =>
            client.PrepareAsync(UpdateSource.Domestic, release, release.Installer, _ => { }, token);
    }

    [Fact]
    public async Task DisconnectedResponseIsARemoteFailureAndLeavesNoStagingFile()
    {
        using DeltaWorkspace work = new();
        using ChannelManifest manifest = new(Version);
        UpdateRelease release = manifest.Read();
        UpdateHandler handler = new(new StreamContent(new InterruptedDownload(new byte[1024])));
        using UpdateClient client = new(handler, manifest.Key, work.Cache);
        UpdateSourceException error = await Assert.ThrowsAsync<UpdateSourceException>(() =>
            client.PrepareAsync(UpdateSource.Domestic, release, release.Installer, _ => { }, default));
        Assert.IsType<IOException>(error.InnerException);
        Assert.Empty(Directory.GetFiles(work.Cache));
        Assert.Equal(new Uri(Domestic + release.FileName), Assert.Single(handler.Requests));
    }

    [Fact]
    public async Task UnwritableCacheIsNotClassifiedAsARemoteFailure()
    {
        using DeltaWorkspace work = new();
        string folder = Path.Combine(work.Cache, "file");
        File.WriteAllText(folder, "local");
        using ChannelManifest manifest = new(Version);
        UpdateRelease release = manifest.Read();
        UpdateHandler handler = new(new ByteArrayContent(new byte[1024]));
        using UpdateClient client = new(handler, manifest.Key, folder);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.PrepareAsync(UpdateSource.GitHub, release, release.Installer, _ => { }, default));
        Assert.Equal("local", File.ReadAllText(folder));
        Assert.DoesNotContain(handler.Requests, uri => uri.Host != "github.com");
    }

    private static HttpResponseMessage Redirect(string target) => new(HttpStatusCode.Found)
    {
        Headers = { Location = new Uri(target, UriKind.RelativeOrAbsolute) }
    };
}
