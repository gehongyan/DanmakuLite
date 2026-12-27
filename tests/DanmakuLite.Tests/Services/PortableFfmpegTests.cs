using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using DanmakuLite.Services.Ffmpeg;
using DanmakuLite.Tests.Translation;
using DanmakuLite.Tests.Updates;

namespace DanmakuLite.Tests.Services;

public sealed class PortableFfmpegTests : IDisposable
{
    [Theory]
    [InlineData("")]
    [InlineData(@"Tools\Current")]
    [InlineData(@"\\remote\users\test")]
    public void MissingOrRemoteProfileCannotReceivePortableDownloads(string root) =>
        Assert.Null(PortableFfmpeg.GetInstallDirectory(root));

    private const string Source =
        "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip";
    private const string Binary = "ffmpeg-9.1-essentials_build/bin/ffmpeg.exe";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DanmakuLite-portable-");
    private string DirectoryPath => Path.Combine(_root.FullName, "9.1");
    private string Target => Path.Combine(DirectoryPath, "ffmpeg.exe");

    // 每个条目只有一段普通文本，测试不会启动外部进程或访问网络。
    private static byte[] Package(params string[] names)
    {
        using MemoryStream memory = new();
        using (ZipArchive archive = new(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string name in names)
            {
                using StreamWriter writer = new(archive.CreateEntry(name).Open());
                writer.Write(name);
            }
        }
        return memory.ToArray();
    }

    private Task InstallAsync(HttpClient client, byte[] expected, CancellationToken ct = default) =>
        PortableFfmpeg.InstallAsync(
            client,
            DirectoryPath,
            expected.Length,
            Convert.ToHexString(SHA256.HashData(expected)),
            ct);

    private void AssertNoFiles() => Assert.Empty(_root.EnumerateFiles("*", SearchOption.AllDirectories));

    [Fact]
    public async Task OnlyThePinnedExecutableIsExtractedFromTheVerifiedRelease()
    {
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DanmakuLite", "Tools", "FFmpeg", "9.1"), PortableFfmpeg.InstallDirectory);
        byte[] package = Package("../outside", "other/ffmpeg.exe", Binary, "ffprobe.exe");
        const string asset = "https://release-assets.githubusercontent.com/example?key=sample";
        int requests = 0;
        using HttpClient client = new(new TranslationRequestHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.Equal(++requests == 1 ? Source : asset, request.RequestUri!.AbsoluteUri);
            return Task.FromResult(requests == 1
                ? new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(asset) } }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(package) });
        }));
        await InstallAsync(client, package);
        Assert.Equal(2, requests);
        Assert.Equal(Target, Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories)).FullName);
        Assert.Equal(Binary, File.ReadAllText(Target));
    }

    [Theory]
    [InlineData("http://release-assets.githubusercontent.com/download")]
    [InlineData("https://release-assets.githubusercontent.com.example.org/download")]
    [InlineData("https://user@release-assets.githubusercontent.com/download")]
    [InlineData("https://objects.githubusercontent.com:3000/download")]
    [InlineData("/untrusted")]
    public async Task RejectsUntrustedRedirectionsBeforeFollowingThem(string location)
    {
        List<string?> requests = [];
        using HttpClient client = new(new TranslationRequestHandler((request, _) =>
        {
            requests.Add(request.RequestUri?.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
            { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } });
        }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => InstallAsync(client, Package(Binary)));
        Assert.Equal(Source, Assert.Single(requests));
        AssertNoFiles();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task TruncatedCorruptedOrOversizedStreamsLeaveNoFiles(int difference)
    {
        byte[] expected = Package(Binary, "readme.txt");
        byte[] actual = new byte[expected.Length + difference];
        Array.Copy(expected, actual, Math.Min(expected.Length, actual.Length));
        if (difference == 0)
        {
            actual[0] ^= 1;
        }

        ByteArrayContent content = new(actual);
        content.Headers.ContentLength = null;
        using HttpClient client = new(new UpdateHandler(content));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InstallAsync(client, expected));
        Assert.Contains("校验失败", error.Message);
        AssertNoFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectsMissingAndDuplicateEntriesEvenWithAMatchingDigest(bool duplicate)
    {
        byte[] package = duplicate ? Package(Binary, Binary) : Package("ffmpeg.exe", "another-build/bin/ffmpeg.exe");
        using HttpClient client = new(new UpdateHandler(new ByteArrayContent(package)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => InstallAsync(client, package));
        AssertNoFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NeverOverwritesAFileCreatedBeforeOrDuringDownload(bool during)
    {
        byte[] package = Package(Binary);
        Directory.CreateDirectory(DirectoryPath);
        if (!during)
        {
            File.WriteAllText(Target, "保留");
        }

        using HttpClient client = new(new TranslationRequestHandler((_, _) =>
        {
            Assert.True(during);
            File.WriteAllText(Target, "保留");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(package)
            });
        }));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InstallAsync(client, package));
        Assert.Contains("未覆盖", error.Message);
        Assert.Equal("保留", File.ReadAllText(Target));
        Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task TimeoutIsReportedAsAnInstallationFailure()
    {
        using HttpClient client = new(new TranslationRequestHandler((_, _) => throw new TaskCanceledException()));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InstallAsync(client, Package(Binary)));
        Assert.Contains("超时", error.Message);
        AssertNoFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UserCancellationPropagatesAndCleansUpTheDownload(bool beforeStart)
    {
        using CancellationTokenSource stop = new();
        byte[] package = Package(Binary);
        UpdateHandler handler = new(new StreamContent(new InterruptedDownload(package, stop)));
        using HttpClient client = new(handler);
        if (beforeStart)
        {
            stop.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => InstallAsync(client, package, stop.Token));
        Assert.Equal(beforeStart ? 0 : 1, handler.Requests.Count);
        AssertNoFiles();
    }

    public void Dispose() => _root.Delete(recursive: true);
}
