using System.IO;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class ChannelSwitchTests
{
    [Fact]
    public void RuntimeProbeDistinguishesDesktopCoreOnlyPreviewAndSelfContained()
    {
        using DeltaWorkspace work = new();
        Assert.True(RuntimeAvailability.Supports(UpdateChannel.AvaloniaStandalone, null));
        Assert.True(RuntimeAvailability.Supports(UpdateChannel.WpfStandalone, null));
        Assert.False(RuntimeAvailability.Supports(UpdateChannel.Wpf, null));
        Assert.False(RuntimeAvailability.Supports(UpdateChannel.Avalonia, work.Cache));
        Write("Microsoft.NETCore.App", "10.0.0-preview.1", "coreclr.dll");
        Write("Microsoft.NETCore.App", "11.0.1", "coreclr.dll");
        Assert.False(RuntimeAvailability.Supports(UpdateChannel.Avalonia, work.Cache));
        Write("Microsoft.NETCore.App", "10.0.8", "coreclr.dll");
        Assert.False(RuntimeAvailability.Supports(UpdateChannel.Wpf, work.Cache));
        Assert.True(RuntimeAvailability.Supports(UpdateChannel.Avalonia, work.Cache));
        Write("Microsoft.WindowsDesktop.App", "10.0.8", "unrelated.dll");
        Assert.False(RuntimeAvailability.Supports(UpdateChannel.Wpf, work.Cache));
        Write("Microsoft.WindowsDesktop.App", "10.0.8", "PresentationFramework.dll");
        Assert.True(RuntimeAvailability.Supports(UpdateChannel.Wpf, work.Cache));

        void Write(string framework, string version, string file)
        {
            string folder = Directory.CreateDirectory(Path.Combine(work.Cache, "shared", framework, version)).FullName;
            File.WriteAllBytes(Path.Combine(folder, file), []);
        }
    }

    [Theory]
    [InlineData("accept", 1, 1, 1)]
    [InlineData("cancel", 1, 0, 0)]
    [InlineData("missing", 0, 0, 0)]
    [InlineData("removed", 1, 1, 0)]
    [InlineData("wrong-channel", 0, 0, 0)]
    [InlineData("no-release", 0, 0, 0)]
    public async Task SameVersionSwitchHasSeparateConsentAndPreflight(
        string scenario,
        int prompts,
        int downloads,
        int launches)
    {
        using ChannelManifest signed = new(AppVersion.Current.ToString(), from: "0.0.0");
        UpdateChannel target = UpdateChannel.Avalonia;
        int checks = 0;
        int asked = 0;
        int fetched = 0;
        int launched = 0;
        UpdateWorkflow workflow = new((source, channel, _) =>
        {
            Assert.Equal(UpdateSource.GitHub, source);
            Assert.Equal(target, channel);
            checks++;
            return Task.FromResult<UpdateRelease?>(scenario switch
            {
                "wrong-channel" => signed.Read(UpdateChannel.WpfStandalone),
                "no-release" => null,
                _ => signed.Read(target)
            });
        }, (_, release, item, _, _) =>
        {
            Assert.Equal(target, release.Channel);
            Assert.Same(release.Installer, item);
            fetched++;
            return Task.FromResult(new PreparedUpdate("test", Stream.Null));
        }, (_, release, switching) =>
        {
            Assert.Equal(target, release.Channel);
            Assert.True(switching);
            launched++;
            return null;
        }, prompt =>
        {
            asked++;
            Assert.Contains(target.Name, prompt);
            Assert.Contains("完整安装包", prompt);
            return Task.FromResult(scenario != "cancel");
        }, _ => scenario != "missing" && (scenario != "removed" || fetched == 0));

        await workflow.RunAsync(false, true, default, target);
        await workflow.RunAsync(true, true, default, UpdateChannel.Current);
        Assert.Equal(0, checks);
        await workflow.RunAsync(true, false, default, target);
        Assert.Equal(1, checks);
        Assert.Equal((prompts, downloads, launches), (asked, fetched, launched));
        Assert.False(workflow.Busy);
        Assert.False(workflow.Downloading);
        Assert.Null(workflow.Version);
        if (scenario is "missing" or "removed")
        {
            Assert.Contains("自包含", workflow.Status);
        }
    }

    [Fact]
    public async Task SwitchingNeverDowngradesOrReplacesPendingNormalUpdate()
    {
        using ChannelManifest newest = new("65535.65535.65535");
        using ChannelManifest older = new("65535.65535.65534");
        UpdateRelease update = newest.Read();
        UpdateWorkflow workflow = new(
            (_, channel, _) => Task.FromResult<UpdateRelease?>(channel == null ? update : older.Read(channel)),
            (_, _, _, _, _) => throw new InvalidOperationException("unexpected download"),
            (_, _, _) => throw new InvalidOperationException("unexpected installation"),
            _ => throw new InvalidOperationException("unexpected prompt"));
        await workflow.RunAsync(false, true, default);
        await workflow.RunAsync(true, false, default, UpdateChannel.AvaloniaStandalone);
        Assert.Equal(update.Version, workflow.Version);
        Assert.Contains("暂无", workflow.Status);
    }

    [Fact]
    public void CacheCleanupOnlyRetiresAppliedPatchesWithExactNamesAndKnownMagic()
    {
        using DeltaWorkspace work = new();
        Version target = new(3, 0, 0);
        Version from = new(2, 0, 1);
        byte[] patch = work.Patch();
        foreach (UpdateChannel channel in UpdateChannel.All)
        {
            File.WriteAllBytes(Path.Combine(work.Cache, channel.DeltaName(target, from)), patch);
        }
        string future = UpdateChannel.Avalonia.DeltaName(new Version(3, 0, 1), target);
        string unrelated = UpdateChannel.Avalonia.DeltaName(target, new Version(1, 0, 0));
        const string unknown = "DanmakuLite-3.0.0-other-fdd-from-2.0.1-win-x64.dldelta";
        File.WriteAllBytes(Path.Combine(work.Cache, unknown), patch);
        File.WriteAllBytes(Path.Combine(work.Cache, future), patch);
        File.WriteAllText(Path.Combine(work.Cache, unrelated), "notes");
        InstalledPackageCleanup.RemoveOlder(work.Cache, target, default);
        Assert.Equal(new[] { future, unrelated, unknown }.Order(), Directory.GetFiles(work.Cache)
            .Select(Path.GetFileName).Order());
    }
}
