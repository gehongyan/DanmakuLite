namespace DanmakuLite.Models.Layout;

internal sealed record FloatingPane(FeedGroup Groups, double Left, double Top, double Width = 336, double Height = 400,
    FeedGroup ReturnTo = FeedGroup.None)
{
    // 副屏可在主屏左侧或上方。
    internal bool HasValidBounds() =>
        Left is >= int.MinValue and <= int.MaxValue && Top is >= int.MinValue and <= int.MaxValue &&
        Width is > 0 and <= int.MaxValue && Height is > 0 and <= int.MaxValue;
}
