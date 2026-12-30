namespace DanmakuLite.Presentation;

// 直播网页的九宫格气泡原图为 114 × 84。四角固定，中间 1 像素沿横向或纵向延展。
internal readonly record struct BubbleSlice(double Source, double Span, double Offset, double Length)
{
    internal static BubbleSlice Column(int part, double width) => Slice(part, width, 114);
    internal static BubbleSlice Row(int part, double height) => Slice(part, height, 84);

    private static BubbleSlice Slice(int part, double available, double pixels)
    {
        double edge = Math.Min(Math.Round(pixels / 5), available / 2);
        double unit = 1 / pixels;
        return part switch
        {
            0 => new(0, 0.5, 0, edge),
            1 => new(0.5, unit, edge, available - edge * 2),
            2 => new(0.5 + unit, 0.5 - unit, available - edge, edge),
            _ => throw new ArgumentOutOfRangeException(nameof(part))
        };
    }
}
