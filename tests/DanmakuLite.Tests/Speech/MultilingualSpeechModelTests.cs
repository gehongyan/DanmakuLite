using System.IO;
using DanmakuLite.Speech;

namespace DanmakuLite.Tests.Speech;

public sealed class MultilingualSpeechModelTests : IDisposable
{
    private readonly string _cache = Path.Combine(AppContext.BaseDirectory, "多语种缓存 " + Guid.NewGuid().ToString("N"));

    [Fact]
    public void PreviousConstructorsStillChooseLightweightChinese()
    {
        Assert.Equal(SpeechLanguage.LightweightChinese, new SpeechModel().Language);
        SpeechModel original = new(_cache);
        Assert.Equal(SpeechLanguage.LightweightChinese, original.Language);
        Assert.Equal("中文实时转写 · Zipformer 14M", original.DisplayName);
        Assert.False(Directory.Exists(_cache));
    }

    [Fact]
    public void UnknownLanguagesAreRejectedBeforeCreatingTheCache()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeechModel(_cache, (SpeechLanguage)999));
        Assert.False(Directory.Exists(_cache));
    }

    [Theory]
    [InlineData(SpeechLanguage.Auto)]
    [InlineData(SpeechLanguage.Mandarin)]
    [InlineData(SpeechLanguage.Cantonese)]
    [InlineData(SpeechLanguage.English)]
    [InlineData(SpeechLanguage.Japanese)]
    [InlineData(SpeechLanguage.Korean)]
    public async Task EachLanguageSelectsSenseVoiceWithoutAutomaticallyDownloading(SpeechLanguage language)
    {
        SpeechModel model = new(_cache, language);
        Assert.Equal(language, model.Language);
        Assert.Equal("多语种转写 · SenseVoice", model.DisplayName);
        Assert.Equal(model.DisplayName, new SpeechModel(language).DisplayName);
        Assert.False(model.IsInstalled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            model.InstallAsync(new Progress<int>(), new CancellationToken(true)));
        Assert.False(Directory.Exists(_cache));
    }

    [Fact]
    public async Task OneCacheServesAllMultilingualModesButCorruptionIsDetectedBeforeAudioIsRead()
    {
        DirectoryInfo folder = Directory.CreateDirectory(Path.Combine(_cache, "sensevoice-int8-2.0.4"));
        foreach ((string? name, int size) in new[]
        {
            ("tokens.txt", 315894), ("model.int8.onnx", 239233841),
            ("onnxruntime.dll", 17799168), ("sherpa-onnx-c-api.dll", 5864960)
        })
        {
            using FileStream file = File.Create(Path.Combine(folder.FullName, name));
            file.SetLength(size);
        }

        Assert.False(new SpeechModel(_cache).IsInstalled);
        foreach (SpeechLanguage language in Enum.GetValues<SpeechLanguage>().Except(
        [
            SpeechLanguage.LightweightChinese
        ]))
        {
            Assert.True(new SpeechModel(_cache, language).IsInstalled);
        }

        SpeechModel model = new(_cache, SpeechLanguage.Auto);
        using MemoryStream audio = new([1, 2]);
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            model.RecognizeAsync(audio, (_, _) => Assert.Fail("损坏模型不应产生字幕"), default));
        Assert.Contains("损坏", error.Message);
        Assert.False(model.IsInstalled);
        Assert.Equal(0, audio.Position);
    }

    public void Dispose()
    {
        if (Directory.Exists(_cache))
        {
            Directory.Delete(_cache, true);
        }
    }
}
