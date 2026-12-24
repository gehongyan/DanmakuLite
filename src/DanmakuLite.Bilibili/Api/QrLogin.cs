namespace DanmakuLite.Bilibili.Api;

public sealed record QrLogin(string Url, string Key)
{
    public override string ToString() => "哔哩哔哩扫码登录";
}
