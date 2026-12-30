namespace DanmakuLite.Bilibili.Api;

/// <summary>当前登录账号在指定房间的发言配置，来自一次用户信息查询。</summary>
/// <param name="Length">文字弹幕长度上限，未知时为空。</param>
/// <param name="Style">服务端当前的弹幕样式。</param>
/// <param name="Medals">发言时展示及账号实际佩戴的灯牌。</param>
public sealed record ComposerProfile(int? Length, DanmakuStyle? Style = null, RoomMedals? Medals = null);
