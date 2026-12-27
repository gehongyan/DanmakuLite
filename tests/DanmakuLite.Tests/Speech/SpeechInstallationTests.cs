using DanmakuLite.Speech.Installation;
using System.IO;
using System.Security.Cryptography;
using DanmakuLite.Speech;

namespace DanmakuLite.Tests.Speech;

public sealed class SpeechInstallationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DanmakuLite-Speech-");

    private static SpeechFile Describe(string name, byte[] data) =>
        new(name, data.Length, Convert.ToHexString(SHA256.HashData(data)));

    [Fact]
    public async Task RepairOnlyReplacesBrokenFilesAndPreservesTheUsersDirectory()
    {
        string target = _root.CreateSubdirectory("target").FullName;
        string staging = _root.CreateSubdirectory("download").FullName;
        SpeechFile intact = Describe("existing", [1]);
        SpeechFile broken = Describe("broken", [2]);
        File.WriteAllBytes(Path.Combine(target, intact.Name), [1]);
        File.WriteAllBytes(Path.Combine(target, broken.Name), [3]);
        File.WriteAllText(Path.Combine(target, "readme"), "保留");
        List<int> progress = [];
        SpeechDownload download = new(staging, 2, new InlineProgress(progress.Add));
        download.Advance(0);
        download.Advance(intact.Size);
        using MemoryStream content = new([2]);

        await download.SaveAsync(content, broken, default);
        await broken.VerifyOrThrowAsync(staging, default);
        await SpeechInstaller.CommitAsync([intact, broken], staging, target, default);

        Assert.Equal([0, 49, 99], progress);
        Assert.True(await intact.VerifyAsync(target, default));
        Assert.True(await broken.VerifyAsync(target, default));
        Assert.Equal("保留", File.ReadAllText(Path.Combine(target, "readme")));
    }

    [Fact]
    public async Task UnexpectedSizeOrContentCannotPassVerification()
    {
        SpeechFile file = Describe("file", [1, 2]);
        SpeechDownload download = new(_root.FullName, 2, new InlineProgress(_ => { }));
        using MemoryStream oversized = new([1, 2, 3]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => download.SaveAsync(oversized, file, default));
        Assert.Equal(0, new FileInfo(Path.Combine(_root.FullName, file.Name)).Length);

        using MemoryStream corrupt = new([2, 1]);
        await download.SaveAsync(corrupt, file, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => file.VerifyOrThrowAsync(_root.FullName, default));
    }

    [Fact]
    public async Task CancelledInstallationDoesNotPublishTheStagingDirectory()
    {
        string staging = _root.CreateSubdirectory("download").FullName;
        string target = Path.Combine(_root.FullName, "target");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SpeechInstaller.CommitAsync([], staging, target, new CancellationToken(true)));

        Assert.False(Directory.Exists(target));
        Assert.True(Directory.Exists(staging));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
