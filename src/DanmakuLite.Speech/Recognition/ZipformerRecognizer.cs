using DanmakuLite.Speech.Installation;
using SherpaOnnx;

namespace DanmakuLite.Speech.Recognition;

internal sealed class ZipformerRecognizer(
    OnlineRecognizer recognizer,
    OnlineStream stream,
    Action<string, bool> report,
    CancellationToken cancellationToken)
{
    private const int SampleRate = PcmFrameReader.SampleRate;
    private string _previous = "";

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
        using OnlineStream stream = recognizer.CreateStream();
        if (stream.Handle == 0)
        {
            throw new InvalidOperationException("本地语音模型加载失败，请检查模型目录及运行库。");
        }

        ZipformerRecognizer decoder = new(recognizer, stream, report, ct);
        await PcmFrameReader.ReadAsync(pcm, decoder.Append, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        // 追加半秒静音，刷新最后一句尚未到达端点的文字。
        stream.AcceptWaveform(SampleRate, new float[SampleRate / 2]);
        stream.InputFinished();
        decoder.Decode(final: true);
    }

    private void Append(float[] samples)
    {
        stream.AcceptWaveform(SampleRate, samples);
        Decode(final: false);
    }

    private void Decode(bool final)
    {
        while (recognizer.IsReady(stream))
        {
            cancellationToken.ThrowIfCancellationRequested();
            recognizer.Decode(stream);
        }

        cancellationToken.ThrowIfCancellationRequested();
        string text = recognizer.GetResult(stream).Text.Trim();
        bool endpoint = final || recognizer.IsEndpoint(stream);
        if (text.Length != 0 && (endpoint || text != _previous))
        {
            report(text, endpoint);
        }

        if (endpoint && !final)
        {
            recognizer.Reset(stream);
        }

        _previous = endpoint ? "" : text;
    }
}
