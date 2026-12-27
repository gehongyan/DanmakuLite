using System.IO;
using DanmakuLite.Speech;
using DanmakuLite.Tests.Views;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Speech;

[Collection(nameof(WpfCollection))]
public sealed class SpeechModelInstallInfoTests(WpfTestHost host)
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "手动安装 " + Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(SpeechLanguage.LightweightChinese, "zh-14m-2.0.4", "约 34 MB", 34405483L, 49018753L, 5)]
    [InlineData(SpeechLanguage.Auto, "sensevoice-int8-2.0.4", "约 249 MB", 248600593L, 263213863L, 3)]
    public void DownloadLinksMatchEachModelAndItsOwnVocabulary(SpeechLanguage language, string folder, string size,
        long downloaded, long installed, int links)
    {
        SpeechModelInstallInfo info = new SpeechModel(_root, language).InstallInfo;
        Assert.Equal(Path.Combine(_root, folder), info.Folder);
        Assert.Equal(downloaded, info.DownloadBytes);
        Assert.Equal(size, info.DownloadSize);
        Assert.Equal(installed, info.InstalledBytes);
        string[] lines = info.ManualInstructions.ReplaceLineEndings("\n").Split('\n');
        string[] addresses = lines.Where(line => line.StartsWith("https://", StringComparison.Ordinal)).ToArray();
        Assert.Equal(links, addresses.Length);
        Assert.Equal("https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/2.0.4/" +
                     "org.k2fsa.sherpa.onnx.runtime.win-x64.2.0.4.nupkg", addresses[0]);
        Assert.Contains("runtimes/win-x64/native/", info.ManualInstructions);
        Assert.Contains("sherpa-onnx-c-api.dll", lines);
        Assert.Contains("onnxruntime.dll", lines);
        Assert.Contains("tokens.txt", lines);
        Assert.Contains("重新校验", info.ManualInstructions);
        Assert.Equal(links + 2, lines.Count(line => line.Length == 64 && line.All(char.IsAsciiHexDigitUpper)));
        string commit = language == SpeechLanguage.Auto
            ? "2365baeacb507f821a0c8120fcee3d484dba7a07" : "204ad334e2e683fd295359930cc16fc0432a23ac";
        Assert.All(addresses.Skip(1), address =>
        {
            Assert.StartsWith("https://huggingface.co/", address);
            Assert.Contains($"/resolve/{commit}/", address);
            Assert.Contains(address.Split('/').Last(), lines);
        });
        Assert.Equal(language == SpeechLanguage.Auto, lines.Contains("model.int8.onnx"));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public Task HelpShowsTheActualDestinationWithoutCreatingIt() => host.RunAsync(() =>
    {
        SpeechModel model = new(_root, SpeechLanguage.Japanese);
        ModelHelpWindow window = new(model);
        try
        {
            Assert.Equal(model.DisplayName, window.ModelTitle.Text);
            Assert.Contains(model.InstallInfo.DownloadSize, window.Sizes.Text);
            Assert.Equal(model.InstallInfo.Folder, window.Destination.Text);
            Assert.True(window.Destination.IsReadOnly);
            Assert.True(window.Instructions.IsReadOnly);
            Assert.Equal(model.InstallInfo.ManualInstructions, window.Instructions.Text);
            Assert.False(Directory.Exists(_root));
        }
        finally
        {
            window.Close();
        }
    });
}
