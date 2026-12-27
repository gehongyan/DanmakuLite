namespace DanmakuLite.Bilibili.Api;

/// <summary>直播接口拒绝请求或响应格式异常。</summary>
/// <param name="code">平台返回码或本地错误码。</param>
/// <param name="message">可向用户展示的错误描述。</param>
public sealed class BilibiliException(int code, string message) : Exception(message)
{
    /// <summary>平台返回码或本地错误码。</summary>
    public int Code { get; } = code;

    internal static BilibiliException FromCode(int code) => new(code, code switch
    {
        -101 or -111 or 401 => "登录已失效，请重新扫码登录。",
        -352 or -403 or -412 or 403 or 412 => $"B 站限制了本次访问（{code}），请稍后再试。",
        -429 or -509 or -799 or 429 => "请求过于频繁，请稍后再试。",
        -404 or 404 => "未找到对应的房间或资源。",
        _ => $"B 站未接受本次请求（{code}）。"
    });

    internal static BilibiliException InvalidResponse() => new(-1, "B 站返回的数据格式异常，请稍后再试。");
}
