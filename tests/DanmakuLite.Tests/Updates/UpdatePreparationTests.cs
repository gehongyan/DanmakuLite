using System.IO;
using System.Net.Http;
using DanmakuLite.Updates;
using static DanmakuLite.Tests.Updates.DeltaWorkspace;

namespace DanmakuLite.Tests.Updates;

public sealed class UpdatePreparationTests
{
    private static readonly Uri Origin = new("https://example.invalid/releases/");

    [Fact]
    public async Task VerifiedPatchOnlyWritesStandbyAndHoldsLeaseUntilHandOff()
    {
        using DeltaWorkspace work = new();
        byte[] bytes = work.Patch();
        using ChannelManifest signed = new(patch: bytes);
        UpdateHandler handler = new(new ByteArrayContent(signed.Bytes), new ByteArrayContent(bytes));
        using HttpClient client = new(handler);
        UpdateFeed feed = new(client, Origin, signed.Key);
        Version current = new(3, 0, 0);
        UpdateRelease release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(current, default));
        UpdateArtifact patch = release.Select(current, UpdateChannel.Wpf, true);
        List<string> status = [];
        using (PreparedUpdate prepared = await UpdatePreparation.PrepareAsync(release, patch,
                   (file, token) => feed.DownloadAsync(file, work.Cache, token),
                   () => work.Layout, status.Add, default))
        {
            Assert.True(prepared.IsDelta);
            Assert.Equal(work.Standby, prepared.Path);
            Assert.Throws<IOException>(() => work.Layout.Lock());
            Assert.Equal("original", File.ReadAllText(Path.Combine(work.Source, Client)));
            Assert.Equal("updated", File.ReadAllText(Path.Combine(work.Standby, Client)));
        }
        using FileStream available = work.Layout.Lock();
        Assert.Contains("还原", Assert.Single(status));
        Assert.Equal([new Uri(Origin, "latest.json"), new Uri(Origin, patch.FileName)], handler.Requests);
    }

    [Theory]
    [InlineData("digest")]
    [InlineData("changed")]
    [InlineData("busy")]
    [InlineData("extra")]
    [InlineData("missing")]
    [InlineData("moved")]
    [InlineData("offline")]
    [InlineData("bad-format")]
    public async Task InvalidPatchFallsBackOnceAndOnlyUsesTheVerifiedFullPackage(string failure)
    {
        using DeltaWorkspace work = new();
        byte[] bytes = failure == "bad-format" ? [5, 4, 3] : work.Patch();
        using ChannelManifest signed = new(patch: bytes);
        UpdateRelease release = signed.Read();
        UpdateArtifact patch = Assert.Single(release.Deltas);
        string path = Path.Combine(work.Cache, patch.FileName);
        string setup = Path.Combine(work.Cache, release.FileName);
        File.WriteAllBytes(path, failure == "digest" ? new byte[bytes.Length] : bytes);
        File.WriteAllBytes(setup, new byte[1024]);
        using FileStream? locked = failure == "busy" ? work.Layout.Lock() : null;
        string running = Path.Combine(work.Source, Client);
        if (failure == "changed")
        {
            File.WriteAllText(running, "different");
        }
        string extra = Path.Combine(work.Standby, "unrelated.txt");
        if (failure == "extra")
        {
            File.WriteAllText(extra, "keep");
        }
        int lookup = 0;
        List<UpdateArtifact> requests = [];
        List<string> status = [];
        using PreparedUpdate prepared = await UpdatePreparation.PrepareAsync(release, patch,
            Download, Find, status.Add, default);
        Assert.False(prepared.IsDelta);
        Assert.Equal(setup, prepared.Path);
        Assert.Equal([patch, release.Installer], requests);
        Assert.Single(status, message => message.Contains("完整包", StringComparison.Ordinal));
        Assert.Equal(failure == "changed" ? "different" : "original", File.ReadAllText(running));
        Assert.Throws<IOException>(() => File.WriteAllBytes(setup, []));
        if (failure == "extra")
        {
            Assert.Equal("keep", File.ReadAllText(extra));
        }

        Task<string> Download(UpdateArtifact artifact, CancellationToken token)
        {
            requests.Add(artifact);
            if (artifact == patch && failure == "offline")
            {
                throw new InvalidOperationException("offline");
            }
            return Task.FromResult(Path.Combine(work.Cache, artifact.FileName));
        }

        InstalledLayout? Find() => failure == "missing" || failure == "moved" && ++lookup > 1 ? null : work.Layout;
    }

    [Fact]
    public async Task UnexpectedChannelOrPriorCancellationNeverStartsAnyDownload()
    {
        using ChannelManifest signed = new();
        UpdateRelease release = signed.Read();
        UpdateRelease other = signed.Read(UpdateChannel.Avalonia);
        int downloads = 0;
        Task<PreparedUpdate> Prepare(UpdateArtifact file, CancellationToken token) =>
            UpdatePreparation.PrepareAsync(release, file, (_, _) =>
            {
                downloads++;
                throw new InvalidOperationException("Unexpected transfer");
            }, () => null, _ => { }, token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Prepare(other.Deltas[0], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Prepare(other.Installer, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Prepare(release.Deltas[0], new CancellationToken(true)));
        Assert.Equal(0, downloads);
    }

    [Fact]
    public async Task CancelDuringPatchNeverTriggersFallbackOrActivation()
    {
        using DeltaWorkspace work = new();
        using CancellationTokenSource stop = new();
        using ChannelManifest signed = new();
        UpdateRelease release = signed.Read();
        int calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            UpdatePreparation.PrepareAsync(release, release.Deltas[0], (_, token) =>
            {
                calls++;
                stop.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.FromResult("not reached");
            }, () => work.Layout, _ => { }, stop.Token));
        Assert.Equal(1, calls);
        Assert.Empty(Directory.GetFiles(work.Standby));
    }

    [Fact]
    public async Task ACorruptedFallbackCannotStart()
    {
        using DeltaWorkspace work = new();
        using ChannelManifest signed = new();
        UpdateRelease release = signed.Read();
        int calls = 0;
        string setup = Path.Combine(work.Cache, release.FileName);
        File.WriteAllBytes(setup, [1, 2]);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            UpdatePreparation.PrepareAsync(release, release.Deltas[0], (_, _) =>
            {
                calls++;
                return Task.FromResult(setup);
            }, () => work.Layout, _ => { }, default));
        Assert.Equal(2, calls);
        Assert.Empty(Directory.GetFiles(work.Standby));
    }

    [Fact]
    public async Task SameVersionSwitchUsesChosenChannelsSignedBytesAndKeepsOtherCachedPackages()
    {
        using DeltaWorkspace work = new();
        using ChannelManifest signed = new();
        UpdateHandler handler = new(new ByteArrayContent(signed.Bytes), new ByteArrayContent(signed.Bytes),
            new ByteArrayContent(new byte[1024]));
        using HttpClient client = new(handler);
        UpdateFeed feed = new(client, Origin, signed.Key);
        Version current = new(3, 0, 1);
        UpdateChannel channel = UpdateChannel.AvaloniaStandalone;
        Assert.Null(await feed.CheckAsync(current, default, channel));
        UpdateRelease release = Assert.IsType<UpdateRelease>(await feed.CheckAsync(current, default, channel, true));
        string other = Path.Combine(work.Cache, UpdateChannel.Wpf.InstallerName(current));
        File.WriteAllText(other, "other");
        string result = await feed.DownloadAsync(release, work.Cache, default);
        Assert.Equal(channel.InstallerName(current), Path.GetFileName(result));
        Assert.Equal(new Uri(Origin, channel.InstallerName(current)), handler.Requests.Last());
        Assert.Equal("other", File.ReadAllText(other));
    }
}
