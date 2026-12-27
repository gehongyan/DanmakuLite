namespace DanmakuLite.Bilibili.Protocol;

/// <summary>一次弹幕连接的认证与服务器信息。</summary>
/// <param name="RoomId">实际房间号。</param>
/// <param name="UserId">当前账号编号，未登录时为零。</param>
/// <param name="Buvid">设备标识。</param>
/// <param name="Token">当前连接的临时票据。</param>
/// <param name="Servers">可选的弹幕服务器。</param>
public sealed record DanmakuConnection(
    long RoomId,
    long UserId,
    string? Buvid,
    string Token,
    IReadOnlyList<Uri> Servers)
{
    internal static bool IsChatServer(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeWss && uri.Port is 443 or 2245
        && uri.HostNameType == UriHostNameType.Dns
            && uri.IdnHost.EndsWith(".chat.bilibili.com", StringComparison.OrdinalIgnoreCase)
        && uri.UserInfo.Length == 0 && uri.PathAndQuery == "/sub" && uri.Fragment.Length == 0;

    // Avoid including the ticket and device identifier in diagnostic output.
    /// <inheritdoc/>
    public override string ToString() => $"直播间 {RoomId}";
}
