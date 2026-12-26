using System.Globalization;
using System.Text;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal static class RoomPresence
{
    private const string Entry = "https://api.live.bilibili.com/xlive/web-room/v1/index/roomEntryAction";
    internal const string HeartbeatPath = "/xlive/rdata-interface/v1/heartbeat/webHeartBeat";
    private const string Heartbeat = "https://live-trace.bilibili.com" + HeartbeatPath;

    internal static async Task RunAsync(BilibiliTransport transport, LoginSession session, long roomId,
        IProgress<string> progress, Action checkLogin, Func<TimeSpan, CancellationToken, Task> delay, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        checkLogin();
        var csrf = session.Get("bili_jct");
        if (string.IsNullOrWhiteSpace(csrf)) throw BilibiliException.FromCode(-101);
        var room = roomId.ToString(CultureInfo.InvariantCulture);
        var referer = $"https://live.bilibili.com/{room}";
        var form = new Dictionary<string, string>
        {
            ["room_id"] = room, ["platform"] = "pc", ["csrf"] = csrf, ["csrf_token"] = csrf, ["visit_id"] = ""
        };
        await transport.RequestAsync(session, Entry, ct, referer, form).ConfigureAwait(false);
        checkLogin();
        progress.Report($"已进入 {room}，等待首次观看心跳");

        // 观看上报独立于弹幕连接。先等满一个周期，之后按服务端给出的间隔继续。
        int seconds = 60;
        while (true)
        {
            await delay(TimeSpan.FromSeconds(seconds), ct).ConfigureAwait(false);
            checkLogin();
            var body = FormattableString.Invariant($"{seconds}|{room}|1|0");
            var hb = Uri.EscapeDataString(Convert.ToBase64String(Encoding.UTF8.GetBytes(body)));
            try
            {
                var reply = await transport.RequestAsync(session, $"{Heartbeat}?hb={hb}&pf=web", ct, referer)
                    .ConfigureAwait(false);
                checkLogin();
                var next = Number(Field(reply, "data"), "next_interval");
                seconds = next is >= 15 and <= 3600 ? (int)next : 60;
                progress.Report($"房间 {room} · {DateTime.Now:HH:mm:ss} 观看心跳成功");
            }
            catch (HttpRequestException)
            {
                checkLogin();
                progress.Report($"房间 {room} 心跳未确认，{seconds} 秒后重试");
            }
        }
    }
}
