using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Api;

/// <summary>账号勋章墙上的一枚灯牌。</summary>
/// <param name="Id">用于佩戴和摘下的勋章编号。</param>
/// <param name="AnchorId">所属主播的用户编号。</param>
/// <param name="AnchorName">主播昵称。</param>
/// <param name="Badge">灯牌的显示信息。</param>
/// <param name="Worn">账号当前是否佩戴。</param>
public sealed record OwnedMedal(long Id, long AnchorId, string AnchorName, FanMedal Badge, bool Worn);
