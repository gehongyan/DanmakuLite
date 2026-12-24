using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class UpdateFeedTests : IDisposable
{
    private static readonly Uri Root = new("https://example.invalid/releases/windows/x64/");
    private static readonly Version Current = new(0, 2, 0);
    private const string Package = "package";
    private readonly string _directory = Path.Combine(AppContext.BaseDirectory, "更新测试 " + Guid.NewGuid().ToString("N"));
    private readonly ECDsa _signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private string Key => Convert.ToBase64String(_signer.ExportSubjectPublicKeyInfo());

    private string Manifest(string version = "0.2.1", long size = 7)
    {
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Package)));
        var data = Encoding.UTF8.GetBytes($"DanmakuLite/win-x64\n{version}\n{size}\n{sha256}\n");
        var signature = Convert.ToBase64String(_signer.SignData(data, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        return JsonSerializer.Serialize(new { version, size, sha256, signature, url = "https://other.invalid/other.exe" });
    }

    [Fact]
    public async Task AuthenticatedUpdateUsesOnlyTheConfiguredDirectoryAndExpectedFileName()
    {
        var handler = new UpdateHandler(new StringContent(Manifest()), new StringContent(Package));
        using var client = new HttpClient(handler);
        var feed = new UpdateFeed(client, Root, Key);
        var release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(Current, default));
        Assert.Equal(new Version(0, 2, 1), release.Version);
        Assert.Equal(7L, release.Size);
        Assert.False(Directory.Exists(_directory));
        var path = await feed.DownloadAsync(release, _directory, default);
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
        using var client = new HttpClient(new UpdateHandler(new StringContent(Manifest(version))));
        Assert.Null(await new UpdateFeed(client, Root, Key).CheckAsync(Current, default));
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
        using var client = new HttpClient(new UpdateHandler(new StringContent(Manifest(version, size))));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new UpdateFeed(client, Root, Key).CheckAsync(Current, default));
    }

    [Fact]
    public async Task InvalidSignatureWrongPublisherAndTamperedMetadataAreRejected()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var original = Manifest();
        var wrongKey = Convert.ToBase64String(other.ExportSubjectPublicKeyInfo());
        foreach (var (body, key) in new[]
        {
            (original, wrongKey),
            (original.Replace("0.2.1", "0.2.9"), Key),
            (original.Replace("\"size\":7", "\"size\":8"), Key),
            (original.Replace("\"signature\":\"", "\"signature\":\"!"), Key),
            (original.Insert(1, "\"version\":\"0.2.0\","), Key),
            ("{}", Key),
            ("<html>", Key)
        })
        {
            using var client = new HttpClient(new UpdateHandler(new StringContent(body)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => new UpdateFeed(client, Root, key).CheckAsync(Current, default));
        }
    }

    [Fact]
    public async Task ManifestLimitAppliesWithoutContentLength()
    {
        var manifest = new StringContent(Manifest() + new string(' ', 16384));
        manifest.Headers.ContentLength = null;
        using var client = new HttpClient(new UpdateHandler(manifest));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateFeed(client, Root, Key).CheckAsync(Current, default));
        Assert.Contains("过大", error.Message);
    }

    [Theory]
    [InlineData("package!")]
    [InlineData("pack")]
    [InlineData("changed")]
    public async Task TruncatedOversizedOrCorruptDownloadsPreserveExistingFilesAndRemoveStaging(string content)
    {
        var package = new StringContent(content);
        package.Headers.ContentLength = null;
        using var client = new HttpClient(new UpdateHandler(new StringContent(Manifest()), package));
        var feed = new UpdateFeed(client, Root, Key);
        var release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(Current, default));
        Directory.CreateDirectory(_directory);
        var previous = Path.Combine(_directory, release.FileName);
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
        using var stop = new CancellationTokenSource();
        var package = new StreamContent(new InterruptedDownload(Encoding.UTF8.GetBytes(Package), stop));
        using var client = new HttpClient(new UpdateHandler(new StringContent(Manifest()), package));
        var feed = new UpdateFeed(client, Root, Key);
        var release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(Current, stop.Token));
        if (cancelBeforeDownload) stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => feed.DownloadAsync(release, _directory, stop.Token));
        if (Directory.Exists(_directory)) Assert.Empty(Directory.GetFiles(_directory));
    }

    [Theory]
    [InlineData("http://example.invalid/")]
    [InlineData("https://example.invalid/releases")]
    [InlineData("https://example.invalid/win/?version=1")]
    [InlineData("https://example.invalid/win/#section")]
    [InlineData("https://name@example.invalid/")]
    public void InsecureOrAmbiguousRootsAreRejected(string url)
    {
        using var client = new HttpClient(new UpdateHandler());
        Assert.Throws<ArgumentException>(() => new UpdateFeed(client, new Uri(url), Key));
    }

    public void Dispose()
    {
        _signer.Dispose();
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
