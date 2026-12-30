namespace DanmakuLite.Bilibili.Api;

/// <summary>当前直播间发送文字和表情弹幕时使用的样式。</summary>
public sealed record DanmakuStyle
{
    /// <summary>未取得房间配置时使用白色滚动弹幕。</summary>
    public static DanmakuStyle Default { get; } = new(0xffffff, 1);

    /// <summary>构造一个平台支持的 RGB 颜色和位置组合。</summary>
    public DanmakuStyle(int color, int mode)
    {
        if (color is < 0 or > 0xffffff)
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }
        if (mode is not (1 or 4 or 5))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }
        Color = color;
        Mode = mode;
    }

    /// <summary>24 位 RGB 颜色。</summary>
    public int Color { get; }

    /// <summary>1 为滚动，4 为底部，5 为顶部。</summary>
    public int Mode { get; }
}
