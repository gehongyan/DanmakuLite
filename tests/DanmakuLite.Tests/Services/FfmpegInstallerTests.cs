using DanmakuLite.Services.Ffmpeg;
using System.Diagnostics;
using System.IO;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class FfmpegInstallerTests
{
    [Fact]
    public void WinGetUsesOnlyTheCurrentUsersAliasAndExactEssentialsPackage()
    {
        var info = FfmpegInstaller.CreateWinGetStartInfo(@"C:\Users\示例 用户\AppData\Local");
        Assert.NotNull(info);
        AssertDirectLaunch(info, @"C:\Users\示例 用户\AppData\Local\Microsoft\WindowsApps\winget.exe");
        Assert.Equal([
            "install", "--id", "Gyan.FFmpeg.Essentials", "--exact", "--source", "winget",
            "--scope", "user", "--no-upgrade", "--silent", "--disable-interactivity"
        ], info.ArgumentList);
    }

    [Fact]
    public void ChocolateyUsesOnlyTheProgramDataBinaryAndCommunitySource()
    {
        var info = FfmpegInstaller.CreateChocolateyStartInfo(@"D:\Program Data");
        Assert.NotNull(info);
        AssertDirectLaunch(info, @"D:\Program Data\chocolatey\bin\choco.exe");
        Assert.Equal([
            "install", "ffmpeg", "--yes", "--no-progress", "--source=https://community.chocolatey.org/api/v2/"
        ], info.ArgumentList);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData(@"tools\bin")]
    [InlineData(@"C:tools")]
    [InlineData(@"\ProgramData")]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\?\C:\ProgramData")]
    [InlineData("//server/share")]
    public void MissingRelativeAndRemoteSpecialFoldersNeverProduceACommand(string folder)
    {
        Assert.Null(FfmpegInstaller.CreateWinGetStartInfo(folder));
        Assert.Null(FfmpegInstaller.CreateChocolateyStartInfo(folder));
    }

    private static void AssertDirectLaunch(ProcessStartInfo info, string expected)
    {
        Assert.Equal(expected, info.FileName);
        Assert.Equal(Path.GetDirectoryName(expected), info.WorkingDirectory);
        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.Empty(info.Verb);
        Assert.Empty(info.Arguments);
        Assert.False(info.RedirectStandardInput);
        Assert.False(info.RedirectStandardOutput);
        Assert.False(info.RedirectStandardError);
    }
}
