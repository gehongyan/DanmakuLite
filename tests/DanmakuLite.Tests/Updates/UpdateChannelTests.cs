using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class UpdateChannelTests
{
    private static readonly Version Previous = new(3, 0, 0);
    private static readonly Version Target = new(3, 0, 1);

    [Theory]
    [InlineData(true, false, "wpf-fdd", "DanmakuLite-3.0.1-win-x64-Setup.exe")]
    [InlineData(true, true, "wpf-scd", "DanmakuLite-3.0.1-wpf-scd-win-x64-Setup.exe")]
    [InlineData(false, false, "avalonia-fdd", "DanmakuLite-3.0.1-avalonia-fdd-win-x64-Setup.exe")]
    [InlineData(false, true, "avalonia-scd", "DanmakuLite-3.0.1-avalonia-scd-win-x64-Setup.exe")]
    public void OnlyManagedSameChannelUpdatesUseExactPatches(bool wpf, bool standalone, string id, string setup)
    {
        using ChannelManifest signed = new();
        UpdateChannel channel = UpdateChannel.FromOptions(wpf, standalone);
        UpdateRelease release = signed.Read(channel);
        Assert.Equal(id, channel.Id);
        Assert.Equal(setup, release.FileName);
        Assert.Equal(wpf, channel.IsWpf);
        Assert.Equal(standalone, channel.SelfContained);
        UpdateArtifact delta = Assert.Single(release.Deltas);
        Assert.Equal($"DanmakuLite-3.0.1-{id}-from-3.0.0-win-x64.dldelta", delta.FileName);
        Assert.Same(delta, release.Select(Previous, channel, true));
        Assert.Same(release.Installer, release.Select(Previous, channel, false));
        Assert.Same(release.Installer, release.Select(new Version(2, 9, 8), channel, true));
        Assert.True(release.IsEligible(Previous, channel, false));
        Assert.False(release.IsEligible(Target, channel, false));
        foreach (UpdateChannel other in UpdateChannel.All.Where(item => item != channel))
        {
            Assert.Same(release.Installer, release.Select(Previous, other, true));
            Assert.True(release.IsEligible(Target, other, true));
            Assert.False(release.IsEligible(Target, other, false));
            Assert.False(release.IsEligible(new Version(3, 1, 0), other, true));
            Assert.False(release.IsEligible(Previous, other, false));
        }
    }

    [Theory]
    [InlineData(100, "100 B")]
    [InlineData(2048, "2 KiB")]
    [InlineData(2097152, "2 MiB")]
    public void TransferSizeRemainsReadableAcrossSmallPatchesAndFullInstallers(int bytes, string expected)
    {
        UpdateArtifact file = new("package", bytes, "hash");
        Assert.Equal(expected, file.DisplaySize);
    }

    [Fact]
    public void CrossChannelInstallerSubstitutionAndMissingChannelsFailClosed()
    {
        using ChannelManifest signed = new();
        JsonObject variants = signed.Data["variants"]!.AsObject();
        variants["avalonia-scd"] = variants["wpf-scd"]!.DeepClone();
        Assert.Throws<InvalidOperationException>(() => signed.Read(UpdateChannel.AvaloniaStandalone, false));
        variants.Remove("avalonia-fdd");
        Assert.Throws<InvalidOperationException>(() => signed.Read(UpdateChannel.Avalonia, false));
        Assert.Equal(Target, signed.Read().Version);
    }

    [Fact]
    public void MissingVariantsStillAllowLegacyRootAndRejectSwitching()
    {
        using SignedManifest old = new();
        byte[] json = Encoding.UTF8.GetBytes(old.Manifest());
        Assert.Equal("DanmakuLite-0.2.1-win-x64-Setup.exe", UpdateRelease.Verify(json, old.Key).FileName);
        Assert.Throws<InvalidOperationException>(() => UpdateRelease.Verify(json, old.Key, UpdateChannel.Avalonia));
    }

    [Theory]
    [InlineData("channel")]
    [InlineData("source")]
    [InlineData("target")]
    [InlineData("signature")]
    [InlineData("duplicate")]
    [InlineData("type")]
    [InlineData("future")]
    [InlineData("size")]
    public void OptionalMalformedDeltaFallsBackToSignedInstallerButFailsReleaseVerification(string change)
    {
        using ChannelManifest signed = new();
        JsonArray deltas = signed.Data["deltas"]!.AsArray();
        JsonNode patch = deltas[0]!;
        switch (change)
        {
            case "channel":
                deltas[0] = signed.Data["variants"]!["avalonia-scd"]!["deltas"]![0]!.DeepClone();
                break;
            case "source":
                patch["from"] = "2.9.9";
                break;
            case "target":
                patch["sha256"] = signed.Data["sha256"]!.DeepClone();
                break;
            case "signature":
                patch["signature"] = "invalid";
                break;
            case "duplicate":
                deltas.Add(patch.DeepClone());
                break;
            case "type":
                signed.Data["deltas"] = true;
                break;
            case "future":
                patch["from"] = "3.0.2";
                break;
            case "size":
                patch["size"] = 0;
                break;
        }
        Assert.Empty(signed.Read(strict: false).Deltas);
        Assert.Throws<InvalidOperationException>(() => signed.Read());
    }

    [Fact]
    public void DuplicateJsonFieldsAndOversizedManifestsAreRejected()
    {
        using ChannelManifest signed = new();
        byte[] duplicate = Encoding.UTF8.GetBytes("{\"version\":\"3.0.1\"," + signed.Data.ToJsonString()[1..]);
        Assert.Throws<InvalidOperationException>(() => UpdateRelease.Verify(duplicate, signed.Key));
        signed.Data["padding"] = new string('a', 16384);
        Assert.Throws<InvalidOperationException>(() => signed.Read());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(69, true)]
    [InlineData(70, false)]
    [InlineData(99, false)]
    public void PatchesMustSaveMoreThanThirtyPercent(int bytes, bool usePatch)
    {
        Assert.Equal(usePatch, UpdateRelease.WorthApplying(bytes, 100));
        if (bytes > 0)
        {
            using ChannelManifest signed = new(full: new byte[100], patch: new byte[bytes]);
            UpdateRelease release = signed.Read();
            Assert.Equal(usePatch, release.Select(Previous, UpdateChannel.Wpf, true).From != null);
        }
    }

    [Fact]
    public void OnlyExactRegisteredFolderExecutableVersionAndChannelQualify()
    {
        const string root = @"C:\Apps\浮幕";
        string exe = Path.Combine(root, "B", "DanmakuLite.Avalonia.exe");
        InstalledLayout? Find(string slot = "B", string? process = null, string id = "avalonia-scd",
            string version = "3.0.0") =>
            InstalledLayout.Match(root, slot, version, id, process ?? exe, Previous, UpdateChannel.AvaloniaStandalone);
        InstalledLayout layout = Assert.IsType<InstalledLayout>(Find());
        Assert.Equal("A", layout.Standby);
        Assert.Null(Find(slot: "A"));
        Assert.Null(Find(slot: ".."));
        Assert.Null(Find(process: Path.Combine(root, "DanmakuLite.exe")));
        Assert.Null(Find(id: "avalonia-fdd"));
        Assert.Null(Find(version: "3.0.0-dev"));
        Assert.Null(Find(version: "3.0.1"));
    }
}
