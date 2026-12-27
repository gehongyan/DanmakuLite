namespace DanmakuLite.Bilibili.Api;

/// <summary>当前登录用户的公开账号信息。</summary>
/// <param name="UserId">用户编号。</param>
/// <param name="Name">显示昵称。</param>
/// <param name="Avatar">已校验的头像地址。</param>
public sealed record Account(long UserId, string Name, string? Avatar);
