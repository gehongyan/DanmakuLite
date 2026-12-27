using DanmakuLite.Services.Downloads;
using System.IO;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class PackageTransferTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(65_535)]
    [InlineData(65_536)]
    [InlineData(65_537)]
    public async Task AcceptsExactLengthAtBufferBoundaries(int size)
    {
        byte[] data = new byte[size];
        Array.Fill(data, (byte)123);
        using MemoryStream input = new(data);
        using MemoryStream output = new();

        await PackageTransfer.CopyExactlyAsync(input, output, size, () => new(), default);

        Assert.Equal(data, output.ToArray());
    }

    [Theory]
    [InlineData(100, 101)]
    [InlineData(200_000, 64)]
    [InlineData(200_000, 65_536)]
    public async Task RejectsShortAndLongStreamsWithoutWritingAnExtraByte(int actual, int expected)
    {
        using MemoryStream input = new(new byte[actual]);
        using MemoryStream output = new();

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PackageTransfer.CopyExactlyAsync(input, output, expected, () => new("长度异常"), default));

        Assert.Equal("长度异常", error.Message);
        Assert.True(output.Length <= expected);
        Assert.Equal(Math.Min(expected + 1, actual), input.Position);
    }
}
