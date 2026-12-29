namespace DanmakuLite.Services.Rooms;

internal static class DanmakuLength
{
    // 发送接口会 Trim。可打印 ASCII 占 1，其余每个 UTF-16 代码单元占 2，代理对自然占 4。
    internal static int CountUnits(ReadOnlySpan<char> draft)
    {
        int units = 0;
        foreach (char value in draft.Trim())
        {
            units += value is >= ' ' and <= '~' ? 1 : 2;
        }
        return units;
    }
}
