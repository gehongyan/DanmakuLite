using System.IO;
using System.Text;
using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class OllamaPullProgressTests
{
    [Fact]
    public async Task IncompleteLineCrossingBufferBoundaryKeepsMonotonicProgress()
    {
        string prefix = "{\"status\":\"pulling\",\"completed\":5,\"total\":10}";
        string firstLine = prefix.PadRight(16 * 1024 - 10) + "\r\n";
        string later = "{\"status\":\"pulling\",\"completed\":1,\"total\":10}\n";
        string final = "{\"status\":\"success\"}";
        using MemoryStream input = new(Encoding.UTF8.GetBytes(firstLine + later + final));
        List<int> values = [];
        OllamaPullProgress reader = new(new InlineProgress(values.Add));

        await reader.ReadAsync(input, default);
        Assert.Equal([50, 100], values);
    }

    [Fact]
    public async Task OverlongLineStopsReadingBeforeAnyCompletionIsReported()
    {
        using MemoryStream input = new(new byte[32_768]);
        OllamaPullProgress reader = new(new InlineProgress(_ => Assert.Fail()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadAsync(input, default));
        Assert.Equal(16_384, input.Position);
    }
}
