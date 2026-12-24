namespace DanmakuLite.Bilibili.Authentication;

internal sealed record SessionCookie(string Name, string Value, DateTime? ExpiresUtc)
{
    public override string ToString() => Name;
}
