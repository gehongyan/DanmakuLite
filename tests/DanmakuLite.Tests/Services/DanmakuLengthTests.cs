using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Tests.Services;

public sealed class DanmakuLengthTests
{
    [Theory]
    [InlineData("", 0)]
    [InlineData(" \t　\r\n", 0)]
    [InlineData("  ! ~  ", 3)]
    [InlineData("ab09-_?", 7)]
    [InlineData("A\tB", 4)]
    [InlineData("a\u007fb", 4)]
    [InlineData("ａｂＣ！", 8)]
    [InlineData("é", 2)]
    [InlineData("e\u0301", 3)]
    [InlineData("A中😀", 7)]
    [InlineData("𠀀", 4)]
    [InlineData("🇨🇳", 8)]
    [InlineData("👩‍💻", 10)]
    public void CountsTheSubmittedTextUsingUtf16Units(string draft, int expected) =>
        Assert.Equal(expected, DanmakuLength.CountUnits(draft));

    [Fact]
    public void PrintableAsciiIncludesBothBoundariesAndInternalSpaces()
    {
        string ascii = new(Enumerable.Range(32, 95).Select(i => (char)i).ToArray());
        Assert.Equal(97, DanmakuLength.CountUnits("[" + ascii + "]"));
    }
}
