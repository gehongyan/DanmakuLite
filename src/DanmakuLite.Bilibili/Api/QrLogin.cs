namespace DanmakuLite.Bilibili.Api;

/// <summary>一次扫码登录所需的临时数据。</summary>
/// <param name="Url">二维码编码的登录地址。</param>
/// <param name="Key">本次登录轮询使用的键。</param>
public sealed record QrLogin(string Url, string Key)
{
    /// <inheritdoc/>
    public override string ToString() => "哔哩哔哩扫码登录";
}
