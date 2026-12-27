using DanmakuLite.Speech.Recognition;
using System.Buffers.Binary;
using System.IO;
using DanmakuLite.Speech;

namespace DanmakuLite.Tests.Speech;

public sealed class PcmFrameReaderTests
{
    [Fact]
    public async Task FramesUseOneBufferAndTheShortFinalFrameDoesNotLeakThePreviousSamples()
    {
        byte[] data = new byte[3_200 + 4];
        Array.Fill(data, (byte)0x7f);
        BinaryPrimitives.WriteInt16LittleEndian(data, short.MinValue);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(2), short.MaxValue);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(3_200), -16_384);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(3_202), 8_192);
        using MemoryStream input = new(data);
        float[]? previous = null;
        int count = 0;

        await PcmFrameReader.ReadAsync(input, samples =>
        {
            Assert.Equal(1_600, samples.Length);
            count++;
            if (previous == null)
            {
                previous = samples;
                Assert.Equal(-1f, samples[0]);
                Assert.Equal(32767f / 32768, samples[1]);
                return;
            }

            Assert.Same(previous, samples);
            Assert.Equal(-0.5f, samples[0]);
            Assert.Equal(0.25f, samples[1]);
            Assert.All(samples.Skip(2), sample => Assert.Equal(0f, sample));
        }, default);

        Assert.Equal(2, count);
        Assert.True(input.CanRead);
    }

    [Fact]
    public async Task OddByteCountIsRejectedBeforeReportingTheBrokenFrame()
    {
        using MemoryStream input = new([1, 2, 3]);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            PcmFrameReader.ReadAsync(input, _ => Assert.Fail("不完整的采样不得交给识别器"), default));
    }

    [Fact]
    public async Task CancellationBetweenFramesStopsWithoutASecondCallback()
    {
        using CancellationTokenSource stop = new();
        using MemoryStream input = new(new byte[6_400]);
        Action cancel = stop.Cancel;
        int count = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PcmFrameReader.ReadAsync(input, _ =>
            {
                count++;
                cancel();
            }, stop.Token));
        Assert.Equal(1, count);
        Assert.True(input.CanRead);
    }
}
