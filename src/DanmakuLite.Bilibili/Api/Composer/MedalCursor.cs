namespace DanmakuLite.Bilibili.Api;

/// <summary>粉丝灯牌列表的续页位置。首批由默认构造函数指定。</summary>
/// <param name="Page">下一次读取的页码。</param>
/// <param name="LightStatus">服务端要求延续的点亮状态，首次读取时不指定。</param>
public sealed record MedalCursor(int Page = 1, int? LightStatus = null);
