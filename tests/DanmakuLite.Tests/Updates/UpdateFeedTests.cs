using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class UpdateFeedTests : IDisposable
{
    private static readonly Uri Root = new("https://example.invalid/releases/windows/x64/");
    private static readonly Version Current = new(0, 2, 0);
    private const string Package = SignedManifest.Package;
    private readonly string _directory = Path.Combine(AppContext.BaseDirectory, "更新测试 " + Guid.NewGuid().ToString("N"));
    private readonly SignedManifest _fixture = new();

    [Fact]
    public async Task AuthenticatedUpdateUsesOnlyTheConfiguredDirectoryAndExpectedFileName()
    {
        UpdateHandler handler = new(new StringContent(_fixture.Manifest()), new StringContent(Package));
        using HttpClient client = new(handler);
        UpdateFeed feed = new(client, Root, _fixture.Key);
        UpdateRelease release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(Current, default));
        Assert.Equal(new Version(0, 2, 1), release.Version);
        Assert.Equal(7L, release.Size);
        Assert.False(Directory.Exists(_directory));
        string path = await feed.DownloadAsync(release, _directory, default);
        const string name = "DanmakuLite-0.2.1-win-x64-Setup.exe";
        Assert.Equal(Path.Combine(_directory, name), path);
        Assert.Equal(Package, await File.ReadAllTextAsync(path));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(_directory)));
        Assert.Equal([new Uri(Root, "latest.json"), new Uri(Root, name)], handler.Requests);
    }

    [Theory]
    [InlineData("0.2.0")]
    [InlineData("0.1.99")]
    public async Task SameOrOlderReleasesCannotTriggerAnUpdate(string version)
    {
        using HttpClient client = new(new UpdateHandler(new StringContent(_fixture.Manifest(version))));
        Assert.Null(await new UpdateFeed(client, Root, _fixture.Key).CheckAsync(Current, default));
    }

    [Fact]
    public async Task ReopeningTheInstallerReusesOnlyTheFileVerifiedAgainstTheLatestManifest()
    {
        UpdateHandler handler = new(new StringContent(_fixture.Manifest()), new StringContent(Package));
        using HttpClient client = new(handler);
        UpdateFeed feed = new(client, Root, _fixture.Key);
        UpdateRelease release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(Current, default));
        string path = await feed.DownloadAsync(release, _directory, default);
        Assert.Equal(2, handler.Requests.Count);

        UpdateHandler retry = new(new StringContent(_fixture.Manifest()));
        using HttpClient secondClient = new(retry);
        UpdateFeed reopened = new(secondClient, Root, _fixture.Key);
        UpdateRelease next = Assert.IsType<UpdateRelease>(await reopened.CheckAsync(Current, default));
        Assert.Equal(path, await reopened.DownloadAsync(next, _directory, default));
        Assert.Equal(new Uri(Root, "latest.json"), Assert.Single(retry.Requests));
        Assert.Equal(Package, await File.ReadAllTextAsync(path));
    }

    [Theory]
    [InlineData("pack")]
    [InlineData("changed")]
    [InlineData("package!")]
    public async Task InvalidCachedInstallerIsReplacedOnlyAfterDownloadingVerifiedBytes(string invalid)
    {
        UpdateRelease release = _fixture.Release();
        string path = Path.Combine(Directory.CreateDirectory(_directory).FullName, release.FileName);
        await File.WriteAllTextAsync(path, invalid);
        UpdateHandler handler = new(new StringContent(Package));
        using HttpClient client = new(handler);
        UpdateFeed feed = new(client, Root, _fixture.Key);

        Assert.Equal(path, await feed.DownloadAsync(release, _directory, default));
        Assert.Equal(new Uri(Root, release.FileName), Assert.Single(handler.Requests));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(_directory)));
        Assert.Equal(Package, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task MatchingDigestDoesNotOverrideSignedSizeOrPermitAFailedReplacement()
    {
        UpdateHandler handler = new(new StringContent(_fixture.Manifest(size: 8)), new StringContent("changed!"));
        using HttpClient client = new(handler);
        UpdateFeed feed = new(client, Root, _fixture.Key);
        UpdateRelease release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(Current, default));
        string path = Path.Combine(Directory.CreateDirectory(_directory).FullName, release.FileName);
        await File.WriteAllTextAsync(path, Package);

        await Assert.ThrowsAsync<InvalidOperationException>(() => feed.DownloadAsync(release, _directory, default));
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(path, Assert.Single(Directory.GetFiles(_directory)));
        Assert.Equal(Package, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task CancelledRequestDoesNotReturnAnExistingValidInstaller()
    {
        UpdateRelease release = _fixture.Release();
        string path = Path.Combine(Directory.CreateDirectory(_directory).FullName, release.FileName);
        await File.WriteAllTextAsync(path, Package);
        UpdateHandler handler = new();
        using HttpClient client = new(handler);
        UpdateFeed feed = new(client, Root, _fixture.Key);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            feed.DownloadAsync(release, _directory, new CancellationToken(true)));
        Assert.Empty(handler.Requests);
        Assert.Equal(Package, await File.ReadAllTextAsync(path));
    }

    [Theory]
    [InlineData("0.2", 7)]
    [InlineData("0.2.0.1", 7)]
    [InlineData("0.3.0-beta.1", 7)]
    [InlineData("0.03.0", 7)]
    [InlineData("65536.0.0", 7)]
    [InlineData("../1.2.3", 7)]
    [InlineData("0.3.0", 0)]
    [InlineData("0.3.0", 33554433)]
    public async Task InvalidVersionOrSizeIsRejectedEvenIfSigned(string version, long size)
    {
        using HttpClient client = new(new UpdateHandler(new StringContent(_fixture.Manifest(version, size))));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateFeed(client, Root, _fixture.Key).CheckAsync(Current, default));
    }

    [Fact]
    public async Task InvalidSignatureWrongPublisherAndTamperedMetadataAreRejected()
    {
        using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string original = _fixture.Manifest();
        string wrongKey = Convert.ToBase64String(other.ExportSubjectPublicKeyInfo());
        foreach ((string? body, string? key) in new[]
        {
            (original, wrongKey),
            (original.Replace("0.2.1", "0.2.9"), _fixture.Key),
            (original.Replace("\"size\":7", "\"size\":8"), _fixture.Key),
            (original.Replace("\"signature\":\"", "\"signature\":\"!"), _fixture.Key),
            (original.Insert(1, "\"version\":\"0.2.0\","), _fixture.Key),
            ("{}", _fixture.Key),
            ("<html>", _fixture.Key)
        })
        {
            using HttpClient client = new(new UpdateHandler(new StringContent(body)));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new UpdateFeed(client, Root, key).CheckAsync(Current, default));
        }
    }

    [Fact]
    public async Task ManifestLimitAppliesWithoutContentLength()
    {
        StringContent manifest = new(_fixture.Manifest() + new string(' ', 16384));
        manifest.Headers.ContentLength = null;
        using HttpClient client = new(new UpdateHandler(manifest));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateFeed(client, Root, _fixture.Key).CheckAsync(Current, default));
        Assert.Contains("过大", error.Message);
    }

    [Theory]
    [InlineData("package!")]
    [InlineData("pack")]
    [InlineData("changed")]
    public async Task TruncatedOversizedOrCorruptDownloadsPreserveExistingFilesAndRemoveStaging(string content)
    {
        StringContent package = new(content);
        package.Headers.ContentLength = null;
        using HttpClient client = new(new UpdateHandler(new StringContent(_fixture.Manifest()), package));
        UpdateFeed feed = new(client, Root, _fixture.Key);
        UpdateRelease release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(Current, default));
        Directory.CreateDirectory(_directory);
        string previous = Path.Combine(_directory, release.FileName);
        await File.WriteAllTextAsync(previous, "previous");
        await Assert.ThrowsAsync<InvalidOperationException>(() => feed.DownloadAsync(release, _directory, default));
        Assert.Equal(previous, Assert.Single(Directory.GetFiles(_directory)));
        Assert.Equal("previous", await File.ReadAllTextAsync(previous));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationNeverLeavesAnUnverifiedExecutable(bool cancelBeforeDownload)
    {
        using CancellationTokenSource stop = new();
        StreamContent package = new(new InterruptedDownload(Encoding.UTF8.GetBytes(Package), stop));
        using HttpClient client = new(new UpdateHandler(new StringContent(_fixture.Manifest()), package));
        UpdateFeed feed = new(client, Root, _fixture.Key);
        UpdateRelease release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(Current, stop.Token));
        if (cancelBeforeDownload)
        {
            stop.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            feed.DownloadAsync(release, _directory, stop.Token));
        if (Directory.Exists(_directory))
        {
            Assert.Empty(Directory.GetFiles(_directory));
        }
    }

    [Theory]
    [InlineData("http://example.invalid/")]
    [InlineData("https://example.invalid/releases")]
    [InlineData("https://example.invalid/win/?version=1")]
    [InlineData("https://example.invalid/win/#section")]
    [InlineData("https://name@example.invalid/")]
    public void InsecureOrAmbiguousRootsAreRejected(string url)
    {
        using HttpClient client = new(new UpdateHandler());
        Assert.Throws<ArgumentException>(() => new UpdateFeed(client, new Uri(url), _fixture.Key));
    }

    public void Dispose()
    {
        _fixture.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }
}
