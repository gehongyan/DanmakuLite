namespace DanmakuLite.Presentation;

// 两端在各自的布局单位下使用相同的标记宽度和动效距离。
internal static class MessageMetrics
{
    internal const double PendingInset = 7;
    internal const double ActionSlide = 9;
    internal const int TransitionMilliseconds = 110;

    internal const double StickerSide = 32;
    internal const double StickerGap = 6;
    internal const double TimeGap = 6;
    internal const double TimeLineGap = 2;
    internal const double MinimumBodyWidth = 88;
    internal const string NumericFont = "Consolas, Cascadia Mono, Courier New";
    internal const double WealthWidth = 36;
    internal const double WealthHeight = 16;
    internal const double WealthGap = 4;
    internal const string WealthFallback = "#39498F";
    internal const double GuardIconSize = 21;
    internal const double GuardNameLeft = GuardIconSize + 2;
}
