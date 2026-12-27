namespace DanmakuLite.Bilibili.Api;

/// <summary>一次扫码登录的进度。</summary>
public enum QrState
{
    /// <summary>等待扫码。</summary>
    Waiting,
    /// <summary>已扫码，等待用户确认。</summary>
    Scanned,
    /// <summary>二维码已过期。</summary>
    Expired,
    /// <summary>已确认登录。</summary>
    Confirmed
}
