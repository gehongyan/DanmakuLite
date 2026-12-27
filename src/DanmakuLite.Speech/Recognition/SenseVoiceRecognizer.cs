using DanmakuLite.Speech.Installation;
using SherpaOnnx;

namespace DanmakuLite.Speech.Recognition;

internal sealed class SenseVoiceRecognizer(OfflineRecognizer recognizer, CancellationToken cancellationToken)
{
    private static OfflineRecognizerConfig CreateConfig(string folder, SpeechLanguage language)
    {
        OfflineRecognizerConfig config = new();
        config.FeatConfig.SampleRate = PcmFrameReader.SampleRate;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.NumThreads = 2;
        config.ModelConfig.Tokens = Path.Combine(folder, SpeechFiles.SenseTokens.Name);
        config.ModelConfig.SenseVoice.Model = Path.Combine(folder, SpeechFiles.SenseModel.Name);
        config.ModelConfig.SenseVoice.UseInverseTextNormalization = 1;
        config.ModelConfig.SenseVoice.Language = language switch
        {
            SpeechLanguage.Auto => "auto",
            SpeechLanguage.Mandarin => "zh",
            SpeechLanguage.Cantonese => "yue",
            SpeechLanguage.English => "en",
            SpeechLanguage.Japanese => "ja",
            SpeechLanguage.Korean => "ko",
            _ => throw new ArgumentOutOfRangeException(nameof(language))
        };

        return config;
    }

    internal static async Task RunAsync(
        string folder,
        SpeechLanguage language,
        Stream pcm,
        Action<string, bool> report,
        CancellationToken ct)
    {
        using OfflineRecognizer model = new(CreateConfig(folder, language));
        SenseVoiceRecognizer decoder = new(model, ct);
        SpeechSegment segment = new(decoder.Decode, report);
        await PcmFrameReader.ReadAsync(pcm, segment.Append, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        segment.Finish();
    }

    private string Decode(float[] samples)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using OfflineStream stream = recognizer.CreateStream();
        if (stream.Handle == 0)
        {
            throw new InvalidOperationException("本地多语种模型加载失败，请检查模型目录及运行库。");
        }

        stream.AcceptWaveform(PcmFrameReader.SampleRate, samples);
        recognizer.Decode(stream);
        cancellationToken.ThrowIfCancellationRequested();
        return stream.Result.Text.Trim();
    }
}
