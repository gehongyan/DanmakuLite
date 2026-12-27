namespace DanmakuLite.Models.Layout;

internal readonly record struct PaneSize(double Width, double Height)
{
    internal static PaneSize Empty => default;
    internal bool IsEmpty => Width == 0 && Height == 0;
}
