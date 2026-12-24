using DanmakuLite.Bilibili.Audio;

namespace DanmakuLite.Bilibili.Tests.Audio;

public sealed class FfmpegLocatorTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DanmakuLite-ffmpeg-");

    private string AddFile(string directory, string name = "ffmpeg.exe")
    {
        string path = Path.Combine(_root.CreateSubdirectory(directory).FullName, name);
        // 空文件足以验证路径解析，定位过程不能启动它。
        File.WriteAllBytes(path, []);
        return path;
    }

    [Fact]
    public void ExplicitExecutableOverridesEveryAutomaticLocation()
    {
        var preferred = AddFile("自定义 工具", "FFmpeg.exe");
        var other = AddFile("other");
        var directory = Path.GetDirectoryName(other)!;
        Assert.Equal(preferred, FfmpegLocator.Find($"  \"{preferred}\"  ", [directory], [directory]));
        Assert.Equal(preferred, FfmpegLocator.Find(preferred));

        File.Delete(preferred);
        Assert.Null(FfmpegLocator.Find(preferred, [directory], [directory]));
    }

    [Theory]
    [InlineData("ffmpeg.exe")]
    [InlineData(@".\tools\ffmpeg.exe")]
    [InlineData(@"C:bin\ffmpeg.exe")]
    [InlineData(@"\tools\ffmpeg.exe")]
    [InlineData(@"\\server\share\ffmpeg.exe")]
    [InlineData(@"\\?\C:\tools\ffmpeg.exe")]
    [InlineData(@"\\.\C:\tools\ffmpeg.exe")]
    [InlineData("//server/share/ffmpeg.exe")]
    public void InvalidExplicitPathNeverFallsBackToAnotherProgram(string input)
    {
        var directory = Path.GetDirectoryName(AddFile("other"))!;
        Assert.Null(FfmpegLocator.Find(input, [directory], [directory]));
    }

    [Fact]
    public void RejectsScriptsOtherExecutablesAndDirectoriesNamedLikeTheBinary()
    {
        foreach (var name in new[] { "ffmpeg.cmd", "ffmpeg.bat", "ffprobe.exe", "ffmpeg.exe.ps1" })
            Assert.Null(FfmpegLocator.Find(AddFile("tools", name), [], []));
        var directory = _root.CreateSubdirectory("ffmpeg.exe").FullName;
        Assert.Null(FfmpegLocator.Find(directory, [], []));
        Assert.Null(FfmpegLocator.Find(null, [_root.FullName], [Path.Combine(_root.FullName, "tools")]));
    }

    [Fact]
    public void InstalledDirectoriesPrecedePathAndMissingLocationsAreSkipped()
    {
        var installed = AddFile("installed");
        var shim = AddFile("shims");
        string[] locations = [Path.Combine(_root.FullName, "missing"), Path.GetDirectoryName(installed)!];
        string?[] paths = [Path.GetDirectoryName(shim)];
        Assert.Equal(installed, FfmpegLocator.Find(null, locations, paths));
        File.Delete(installed);
        Assert.Equal(shim, FfmpegLocator.Find("", locations, paths));
    }

    [Fact]
    public void FreshEnvironmentPathsWinOverTheInheritedPath()
    {
        var first = AddFile("machine");
        var second = AddFile("user space");
        var third = AddFile("old process");
        var path = string.Join(Path.PathSeparator, "", ".", "bin", "  ", $"\"{Path.GetDirectoryName(second)}\"");
        string?[] paths = [null, Path.GetDirectoryName(first), path, Path.GetDirectoryName(third)];
        Assert.Equal(first, FfmpegLocator.Find(null, [], paths));
        File.Delete(first);
        Assert.Equal(second, FfmpegLocator.Find(null, [], paths));
        File.Delete(second);
        Assert.Equal(third, FfmpegLocator.Find(null, [], paths));
    }

    [Fact]
    public void QuotedPathDirectoryExpandsEnvironmentVariables()
    {
        var executable = AddFile("FFmpeg tools");
        var variable = OperatingSystem.IsWindows() ? "TEMP" : "HOME";
        var basePath = Environment.GetEnvironmentVariable(variable)!;
        var part = Path.GetRelativePath(basePath, Path.GetDirectoryName(executable)!);
        string directory = Path.Combine($"%{variable}%", part);
        Assert.Equal(executable, FfmpegLocator.Find(null, [], [$" \"{directory}\" "]));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
