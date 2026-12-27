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
        string preferred = AddFile("自定义 工具", "FFmpeg.exe");
        string other = AddFile("other");
        string? directory = Path.GetDirectoryName(other);
        Assert.NotNull(directory);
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
        string? directory = Path.GetDirectoryName(AddFile("other"));
        Assert.NotNull(directory);
        Assert.Null(FfmpegLocator.Find(input, [directory], [directory]));
    }

    [Fact]
    public void RejectsScriptsOtherExecutablesAndDirectoriesNamedLikeTheBinary()
    {
        foreach (string name in new[] { "ffmpeg.cmd", "ffmpeg.bat", "ffprobe.exe", "ffmpeg.exe.ps1" })
        {
            Assert.Null(FfmpegLocator.Find(AddFile("tools", name), [], []));
        }

        string directory = _root.CreateSubdirectory("ffmpeg.exe").FullName;
        Assert.Null(FfmpegLocator.Find(directory, [], []));
        Assert.Null(FfmpegLocator.Find(null, [_root.FullName], [Path.Combine(_root.FullName, "tools")]));
    }

    [Fact]
    public void InstalledDirectoriesPrecedePathAndMissingLocationsAreSkipped()
    {
        string installed = AddFile("installed");
        string shim = AddFile("shims");
        string? location = Path.GetDirectoryName(installed);
        Assert.NotNull(location);
        string[] locations = [Path.Combine(_root.FullName, "missing"), location];
        string?[] paths = [Path.GetDirectoryName(shim)];
        Assert.Equal(installed, FfmpegLocator.Find(null, locations, paths));
        File.Delete(installed);
        Assert.Equal(shim, FfmpegLocator.Find("", locations, paths));
    }

    [Fact]
    public void FreshEnvironmentPathsWinOverTheInheritedPath()
    {
        string first = AddFile("machine");
        string second = AddFile("user space");
        string third = AddFile("old process");
        string path = string.Join(Path.PathSeparator, "", ".", "bin", "  ", $"\"{Path.GetDirectoryName(second)}\"");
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
        string executable = AddFile("FFmpeg tools");
        string variable = OperatingSystem.IsWindows() ? "TEMP" : "HOME";
        string? basePath = Environment.GetEnvironmentVariable(variable);
        Assert.NotNull(basePath);
        string? folder = Path.GetDirectoryName(executable);
        Assert.NotNull(folder);
        string part = Path.GetRelativePath(basePath, folder);
        string directory = Path.Combine($"%{variable}%", part);
        Assert.Equal(executable, FfmpegLocator.Find(null, [], [$" \"{directory}\" "]));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
