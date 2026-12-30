namespace DanmakuLite.Bilibili.Api;

/// <summary>一次发送框操作固定绑定的房间、主播和发言账号。</summary>
/// <param name="RoomId">正式房号。</param>
/// <param name="AnchorId">主播用户编号。</param>
/// <param name="UserId">登录账号的用户编号。</param>
public sealed record ComposerTarget(long RoomId, long AnchorId, long UserId);
