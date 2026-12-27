using System.Globalization;
using System.Text;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal static class RoomPresence
{
    private const string RoomApi = "https://api.live.bilibili.com/xlive/web-room/v1/index/";
    internal const string HeartbeatPath = "/xlive/rdata-interface/v1/heartbeat/webHeartBeat";
    private const string Heartbeat = "https://live-trace.bilibili.com" + HeartbeatPath;

    internal static async Task RunAsync(BilibiliTransport transport, LoginSession session, Wbi signer, long roomId, long userId,
        IProgress<string> progress, Func<string> requireLogin, Func<TimeSpan, CancellationToken, Task> delay, CancellationToken ct)
    {
        requireLogin();
        var room = roomId.ToString(CultureInfo.InvariantCulture);
        var referer = $"https://live.bilibili.com/{room}";

        // 网页先初始化当前用户在房间内的身份。这一步也可能触发进场，不能放进心跳循环。
        var userQuery = signer.Sign(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ("room_id", room), ("from", "0"), ("not_mock_enter_effect", "1"), ("web_location", "0.0"));
        var user = await transport.RequestAsync(session, RoomApi + "getInfoByUser?" + userQuery, ct, referer)
            .ConfigureAwait(false);
        var csrf = requireLogin();
        var info = Field(AcceptedData(user), "info");
        if (Number(info, "uid") is not { } current) throw BilibiliException.InvalidResponse();
        if (current != userId) throw BilibiliException.FromCode(-101);

        // 初始化可能更新 Cookie。使用最新的令牌，房号按网页请求的数字类型发送。
        var entryQuery = signer.Sign(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ("csrf", csrf));
        var json = JsonSerializer.Serialize(new { room_id = roomId, platform = "pc" });
        var entry = await transport.RequestAsync(session, RoomApi + "roomEntryAction?" + entryQuery, ct, referer,
            new StringContent(json, Encoding.UTF8, "application/json")).ConfigureAwait(false);
        requireLogin();
        AcceptedData(entry);
        progress.Report($"房间 {room} · 接口已受理进房请求，等待首次心跳");

        // 观看上报独立于弹幕连接。先等满一个周期，之后按服务端给出的间隔继续。
        int seconds = 60;
        while (true)
        {
            await delay(TimeSpan.FromSeconds(seconds), ct).ConfigureAwait(false);
            requireLogin();
            var body = FormattableString.Invariant($"{seconds}|{room}|1|0");
            var hb = Uri.EscapeDataString(Convert.ToBase64String(Encoding.UTF8.GetBytes(body)));
            try
            {
                var reply = await transport.RequestAsync(session, $"{Heartbeat}?hb={hb}&pf=web", ct, referer)
                    .ConfigureAwait(false);
                requireLogin();
                var next = Number(AcceptedData(reply), "next_interval");
                seconds = next is >= 15 and <= 3600 ? (int)next : 60;
                progress.Report($"房间 {room} · {DateTime.Now:HH:mm:ss} 观看心跳成功");
            }
            catch (HttpRequestException)
            {
                requireLogin();
                progress.Report($"房间 {room} 心跳未确认，{seconds} 秒后重试");
            }
        }
    }

    private static JsonElement AcceptedData(JsonElement reply)
    {
        var data = Field(reply, "data");
        if (Text(data, "v_voucher").Length > 0) throw BilibiliException.FromCode(-352);
        return data;
    }
}
