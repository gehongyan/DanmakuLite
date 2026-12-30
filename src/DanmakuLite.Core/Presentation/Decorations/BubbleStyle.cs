namespace DanmakuLite.Presentation;

internal readonly record struct BubbleStyle(string? ImageUrl, uint? Tint, double CornerInset)
{
    // 待处理行优先保留金色提示。普通行沿用资源自身的透明度。
    internal const double PendingOpacity = 0.28;

    internal static BubbleStyle? Resolve(ChatDecoration? decoration)
    {
        if (decoration == null)
        {
            return null;
        }
        string? url = ChatArt.Bubble(decoration.BubbleId);
        uint? tint = decoration.BubbleColor is >= 0 and <= 0xFFFFFF and int rgb ? 0x1A000000u | (uint)rgb : null;
        if (url == null && tint == null)
        {
            return null;
        }

        // 荣耀等级与基础舰队气泡仅有底色，其余按网页素材右下角的徽记留出空间。
        bool simple = decoration.BubbleId is >= 4 and <= 8 or >= 41 and <= 43;
        return new BubbleStyle(url, tint, url == null || simple ? 0 : 14);
    }
}
