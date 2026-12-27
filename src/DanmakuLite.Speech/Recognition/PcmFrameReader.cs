using System.Buffers.Binary;

namespace DanmakuLite.Speech.Recognition;

/// <summary>将 FFmpeg 的单声道有符号 16 位 PCM 按 100 毫秒分帧，末帧不足时补静音。</summary>
internal static class PcmFrameReader
{
    internal const int SampleRate = 16_000;
    internal const int SamplesPerFrame = SampleRate / 10;
    private const float SampleScale = 1f / 32_768;

    // 两个缓冲区在整个音频流内复用。接收方需要跨帧保留样本时自行复制。
    internal static async Task ReadAsync(Stream pcm, Action<float[]> consume, CancellationToken ct)
    {
        float[] samples = new float[SamplesPerFrame];
        byte[] buffer = new byte[SamplesPerFrame * sizeof(short)];
        while (true)
        {
            int count = await pcm.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct)
                .ConfigureAwait(false);
            if (count == 0)
            {
                return;
            }

            if (count % sizeof(short) != 0)
            {
                throw new InvalidDataException("语音数据不完整。");
            }

            ct.ThrowIfCancellationRequested();
            int valid = count / sizeof(short);
            for (int i = 0; i < valid; i++)
            {
                samples[i] = BinaryPrimitives.ReadInt16LittleEndian(buffer.AsSpan(i * sizeof(short))) * SampleScale;
            }

            samples.AsSpan(valid).Clear();
            consume(samples);
        }
    }
}
