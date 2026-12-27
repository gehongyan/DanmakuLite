using DanmakuLite.Speech.Installation;
using SherpaOnnx;

namespace DanmakuLite.Speech.Recognition;

internal static class ZipformerRecognizer
{
    private const int SampleRate = PcmFrameReader.SampleRate;

    private static OnlineRecognizerConfig CreateConfig(string folder)
    {
        OnlineRecognizerConfig config = new()
        {
            EnableEndpoint = 1,
            Rule1MinTrailingSilence = 2.4f,
            Rule2MinTrailingSilence = 0.8f,
            Rule3MinUtteranceLength = 18f
        };
        config.FeatConfig.SampleRate = SampleRate;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.NumThreads = 2;
        config.ModelConfig.Tokens = Path.Combine(folder, SpeechFiles.Tokens.Name);
        config.ModelConfig.Transducer.Encoder = Path.Combine(folder, SpeechFiles.Encoder.Name);
        config.ModelConfig.Transducer.Decoder = Path.Combine(folder, SpeechFiles.Decoder.Name);
        config.ModelConfig.Transducer.Joiner = Path.Combine(folder, SpeechFiles.Joiner.Name);
        return config;
    }

    internal static async Task RunAsync(
        string folder,
        Stream pcm,
        Action<string, bool> report,
        CancellationToken ct)
    {
        using OnlineRecognizer recognizer = new(CreateConfig(folder));
        using var stream = recognizer.CreateStream();
        if (stream.Handle == 0)
            throw new InvalidOperationException("本地语音模型加载失败，请检查模型目录及运行库。");
        string previous = "";

        void Decode(bool final)
        {
            while (recognizer.IsReady(stream))
            {
                ct.ThrowIfCancellationRequested();
                recognizer.Decode(stream);
            }
            ct.ThrowIfCancellationRequested();
            var text = recognizer.GetResult(stream).Text.Trim();
            var endpoint = final || recognizer.IsEndpoint(stream);
            if (text.Length != 0 && (endpoint || text != previous)) report(text, endpoint);
            if (endpoint && !final) recognizer.Reset(stream);
            previous = endpoint ? "" : text;
        }

        await PcmFrameReader.ReadAsync(pcm, samples =>
        {
            stream.AcceptWaveform(SampleRate, samples);
            Decode(false);
        }, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        // 追加半秒静音，刷新最后一句尚未到达端点的文字。
        stream.AcceptWaveform(SampleRate, new float[SampleRate / 2]);
        stream.InputFinished();
        Decode(true);
    }
}
