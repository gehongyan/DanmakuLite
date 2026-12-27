using System.IO;
using DanmakuLite.Speech;

namespace DanmakuLite.Tests.Speech;

public sealed class SpeechModelTests : IDisposable
{
    private readonly string _cache = Path.Combine(AppContext.BaseDirectory, "语音缓存 " + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ReadingInstallationStateAndCancellingBeforeDownloadDoNotWriteToDisk()
    {
        SpeechModel model = new(_cache);
        Assert.False(model.IsInstalled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            model.InstallAsync(new Progress<int>(), new CancellationToken(true)));
        Assert.False(Directory.Exists(_cache));
    }

    [Fact]
    public async Task MissingModelFailsBeforeReadingOrClosingAudio()
    {
        SpeechModel model = new(_cache);
        using MemoryStream audio = new([1, 2]);
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            model.RecognizeAsync(audio, (_, _) => Assert.Fail("未安装时不应产生字幕"), default));
        Assert.Contains("重新安装", error.Message);
        Assert.False(model.IsInstalled);
        Assert.Equal(0, audio.Position);
    }

    [Fact]
    public async Task CancelledRecognitionSkipsModelInitialization()
    {
        SpeechModel model = new(_cache);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            model.RecognizeAsync(Stream.Null, (_, _) => Assert.Fail("取消后不应产生字幕"), new CancellationToken(true)));
        Assert.False(Directory.Exists(_cache));
    }

    [Fact]
    public async Task CorruptedCacheOfExpectedSizeIsRejectedBeforeAnyNativeCodeLoads()
    {
        string folder = Path.Combine(_cache, "zh-14m-2.0.4");
        Directory.CreateDirectory(folder);
        foreach ((string? name, int size) in new[]
        {
            ("tokens.txt", 48697), ("encoder-epoch-99-avg-1.int8.onnx", 21621684),
            ("decoder-epoch-99-avg-1.int8.onnx", 1888682), ("joiner-epoch-99-avg-1.int8.onnx", 1795562),
            ("onnxruntime.dll", 17799168), ("sherpa-onnx-c-api.dll", 5864960)
        })
        {
            using FileStream file = File.Create(Path.Combine(folder, name));
            file.SetLength(size);
        }
        SpeechModel model = new(_cache);
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            model.RecognizeAsync(Stream.Null, (_, _) => Assert.Fail("损坏模型不应产生字幕"), default));
        Assert.Contains("损坏", error.Message);
        Assert.False(model.IsInstalled);
    }

    public void Dispose()
    {
        if (Directory.Exists(_cache))
        {
            Directory.Delete(_cache, true);
        }
    }
}
