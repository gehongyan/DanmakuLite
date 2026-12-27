namespace DanmakuLite.Presentation.Virtualization;

// 历史行只保留高度，进入视口后才分配容器。Index 仅在容器存活期间有效。
internal sealed class FeedRow<T> where T : class
{
    internal const double EstimatedHeight = 32;
    internal double Height { get; set; } = EstimatedHeight;
    internal T? Container { get; set; }
    internal object? RecycleKey { get; set; }
    internal int Index { get; set; } = -1;
}
