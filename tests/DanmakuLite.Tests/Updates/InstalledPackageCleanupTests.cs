using System.IO;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class InstalledPackageCleanupTests
{
    private static readonly Version Current = new(0, 10, 2);

    [Fact]
    public void CleanupRequiresTheRegisteredInstallationPathAndRunningVersion()
    {
        const string directory = @"C:\Apps\浮幕";
        const string process = @"C:\Apps\浮幕\DanmakuLite.exe";
        Assert.True(InstalledPackageCleanup.IsInstalled(process, Current, directory, "0.10.2"));
        Assert.True(InstalledPackageCleanup.IsInstalled(process, Current, @"c:\apps\浮幕\", "0.10.2"));
        Assert.False(InstalledPackageCleanup.IsInstalled(process, Current, directory, "0.10.1"));
        Assert.False(InstalledPackageCleanup.IsInstalled(process, Current, directory, "0.10.2-alpha"));
        Assert.False(InstalledPackageCleanup.IsInstalled(process, Current, @"C:\Portable", "0.10.2"));
        Assert.False(InstalledPackageCleanup.IsInstalled(process, Current, null, "0.10.2"));
        Assert.False(InstalledPackageCleanup.IsInstalled(null, Current, directory, "0.10.2"));
    }

    [Theory]
    [InlineData("DanmakuLite-0.9.99-win-x64-Setup.exe", "0.9.99", true)]
    [InlineData("DanmakuLite-0.10.1-win-x64-Setup.exe", "0.10.1", true)]
    [InlineData("DanmakuLite-0.10.2-win-x64-Setup.exe", "0.10.2", false)]
    [InlineData("DanmakuLite-0.10.3-win-x64-Setup.exe", "0.10.3", false)]
    [InlineData("DanmakuLite-0.10.0-win-x64-Setup.exe", "0.10.1", false)]
    [InlineData("DanmakuLite-0.10.0-win-x64-Setup.exe", null, false)]
    [InlineData("DanmakuLite-0.10.0.0-win-x64-Setup.exe", "0.10.0.0", false)]
    [InlineData("DanmakuLite-0.09.1-win-x64-Setup.exe", "0.09.1", false)]
    [InlineData("DanmakuLite-0.7.1-win-arm64-Setup.exe", "0.7.1", false)]
    [InlineData("DanmakuLite-0.7.1-win-x64-Setup.exe.tmp", "0.7.1", false)]
    [InlineData("备份-DanmakuLite-0.7.1-win-x64-Setup.exe", "0.7.1", false)]
    public void OnlyExactNamesMatchingAnOlderStablePackageQualify(string name, string? version, bool eligible) =>
        Assert.Equal(eligible, InstalledPackageCleanup.IsOlderInstaller(name, version, Current));

    [Fact]
    public void MissingDirectoryIsNotCreatedAndUnrelatedFilesAreNotDeleted()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "旧包测试 " + Guid.NewGuid().ToString("N"));
        InstalledPackageCleanup.RemoveOlder(folder, Current, default);
        Assert.False(Directory.Exists(folder));
        Directory.CreateDirectory(folder);
        try
        {
            string name = UpdateChannel.Wpf.InstallerName(new Version(0, 9, 1));
            string unrelated = Path.Combine(folder, name);
            string backup = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "备份")).FullName, name);
            File.WriteAllText(unrelated, "unknown");
            File.WriteAllText(backup, "backup");
            InstalledPackageCleanup.RemoveOlder(folder, Current, default);
            Assert.Equal("unknown", File.ReadAllText(unrelated));
            Assert.Equal("backup", File.ReadAllText(backup));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
