using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SherpaOnnx;

namespace DanmakuLite.Speech;

internal static class SpeechRecognizer
{
    private const int SampleRate = 16000;
    private static readonly Lock RuntimeLock = new();
    private static nint _library;

    private static void LoadRuntime(string folder)
    {
        lock (RuntimeLock)
        {
            if (_library != 0) return;
            var assembly = typeof(OnlineRecognizer).Assembly;
            var handle = NativeLibrary.Load(Path.Combine(folder, SpeechFiles.Sherpa.Name), assembly,
                DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
            NativeLibrary.SetDllImportResolver(assembly,
                (name, _, _) => name == "sherpa-onnx-c-api" ? handle : 0);
            _library = handle;
        }
    }

    internal static Task RunAsync(string folder, SpeechLanguage language, Stream pcm, Action<string, bool> report,
        CancellationToken ct)
    {
        LoadRuntime(folder);
        return language == SpeechLanguage.LightweightChinese
            ? RunZipformerAsync(folder, pcm, report, ct)
            : SenseVoiceRecognizer.RunAsync(folder, language, pcm, report, ct);
    }

    private static async Task RunZipformerAsync(string folder, Stream pcm, Action<string, bool> report, CancellationToken ct)
    {
        var config = new OnlineRecognizerConfig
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
        using var recognizer = new OnlineRecognizer(config);
        using var stream = recognizer.CreateStream();
        if (stream.Handle == 0)
            throw new InvalidOperationException("本地语音模型加载失败，请检查模型目录及运行库。");
        var previous = "";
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

        await ReadFramesAsync(pcm, samples =>
        {
            stream.AcceptWaveform(SampleRate, samples);
            Decode(false);
        }, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        stream.AcceptWaveform(SampleRate, new float[SampleRate / 2]);
        stream.InputFinished();
        Decode(true);
    }

    // Deliver 100 ms at a time. Consumers must copy any samples retained across calls.
    internal static async Task ReadFramesAsync(Stream pcm, Action<float[]> consume, CancellationToken ct)
    {
        var samples = new float[SampleRate / 10];
        var buffer = new byte[samples.Length * sizeof(short)];
        while (true)
        {
            int count = await pcm.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct)
                .ConfigureAwait(false);
            if (count == 0) break;
            if ((count & 1) != 0) throw new InvalidDataException("语音数据不完整。");
            if (count < buffer.Length) Array.Clear(samples);
            for (int i = 0; i < count / 2; i++)
                samples[i] = BinaryPrimitives.ReadInt16LittleEndian(buffer.AsSpan(i * 2)) / 32768f;
            ct.ThrowIfCancellationRequested();
            consume(samples);
        }
    }
}
