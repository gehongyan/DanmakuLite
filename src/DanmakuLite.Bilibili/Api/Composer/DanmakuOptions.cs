namespace DanmakuLite.Bilibili.Api;

/// <summary>账号在本房间可选及尚未解锁的弹幕样式。</summary>
/// <param name="Colors">分组颜色。</param>
/// <param name="Modes">滚动、顶部和底部选项。</param>
public sealed record DanmakuOptions(IReadOnlyList<DanmakuOption> Colors, IReadOnlyList<DanmakuOption> Modes);
