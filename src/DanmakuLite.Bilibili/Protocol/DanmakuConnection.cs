namespace DanmakuLite.Bilibili.Protocol;

public sealed record DanmakuConnection(
    long RoomId,
    long UserId,
    string? Buvid,
    string Token,
    IReadOnlyList<Uri> Servers)
{
    internal static bool IsChatServer(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeWss && uri.Port is 443 or 2245 &&
        uri.HostNameType == UriHostNameType.Dns && uri.IdnHost.EndsWith(".chat.bilibili.com", StringComparison.OrdinalIgnoreCase) &&
        uri.UserInfo.Length == 0 && uri.PathAndQuery == "/sub" && uri.Fragment.Length == 0;

    // Avoid including the ticket and device identifier in diagnostic output.
    public override string ToString() => $"直播间 {RoomId}";
}
