using System.IO;
using DanmakuLite.Speech;

namespace DanmakuLite.Tests.Speech;

public sealed class SpeechModelTests : IDisposable
{
    private readonly string _cache = Path.Combine(AppContext.BaseDirectory, "语音缓存 " + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ReadingInstallationStateAndCancellingBeforeDownloadDoNotWriteToDisk()
    {
        var model = new SpeechModel(_cache);
        Assert.False(model.IsInstalled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            model.InstallAsync(new Progress<int>(), new CancellationToken(true)));
        Assert.False(Directory.Exists(_cache));
    }

    [Fact]
    public async Task MissingModelFailsBeforeReadingOrClosingAudio()
    {
        var model = new SpeechModel(_cache);
        using var audio = new MemoryStream([1, 2]);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            model.RecognizeAsync(audio, (_, _) => Assert.Fail("未安装时不应产生字幕"), default));
        Assert.Contains("重新安装", error.Message);
        Assert.False(model.IsInstalled);
        Assert.Equal(0, audio.Position);
    }

    [Fact]
    public async Task CancelledRecognitionSkipsModelInitialization()
    {
        var model = new SpeechModel(_cache);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            model.RecognizeAsync(Stream.Null, (_, _) => Assert.Fail("取消后不应产生字幕"), new CancellationToken(true)));
        Assert.False(Directory.Exists(_cache));
    }

    [Fact]
    public async Task CorruptedCacheOfExpectedSizeIsRejectedBeforeAnyNativeCodeLoads()
    {
        var folder = Path.Combine(_cache, "zh-14m-2.0.4");
        Directory.CreateDirectory(folder);
        foreach (var (name, size) in new (string, int)[]
        {
            ("tokens.txt", 48697), ("encoder-epoch-99-avg-1.int8.onnx", 21621684),
            ("decoder-epoch-99-avg-1.int8.onnx", 1888682), ("joiner-epoch-99-avg-1.int8.onnx", 1795562),
            ("onnxruntime.dll", 17799168), ("sherpa-onnx-c-api.dll", 5864960)
        })
        {
            using var file = File.Create(Path.Combine(folder, name));
            file.SetLength(size);
        }
        var model = new SpeechModel(_cache);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            model.RecognizeAsync(Stream.Null, (_, _) => Assert.Fail("损坏模型不应产生字幕"), default));
        Assert.Contains("损坏", error.Message);
        Assert.False(model.IsInstalled);
    }

    public void Dispose()
    {
        if (Directory.Exists(_cache)) Directory.Delete(_cache, true);
    }
}
