using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Api;

/// <summary>直播间展示与账号佩戴可能不同。进房接口有时只返回所属主播，勋章编号为零。</summary>
/// <param name="Display">直播间决定展示的灯牌。</param>
/// <param name="DisplayId">展示的灯牌编号。</param>
/// <param name="WornId">账号佩戴的灯牌编号。</param>
/// <param name="DisplayAnchorId">展示的灯牌所属主播。</param>
/// <param name="WornAnchorId">账号佩戴的灯牌所属主播。</param>
/// <param name="Wearing">账号是否佩戴，接口未说明时为空。</param>
public sealed record RoomMedals(
    FanMedal? Display,
    long DisplayId,
    long WornId,
    long DisplayAnchorId = 0,
    long WornAnchorId = 0,
    bool? Wearing = null);
