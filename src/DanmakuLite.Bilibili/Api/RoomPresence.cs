using System.Globalization;
using System.Text;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

// 每次进房绑定当时的账号快照。切换账号后，旧心跳不会跟随新账号继续上报。
internal sealed class RoomPresence(BilibiliTransport transport, AccountApi account, long roomId, long userId)
{
    private const string RoomApi = BilibiliTransport.LiveApi + "/xlive/web-room/v1/index/";
    internal const string HeartbeatPath = "/xlive/rdata-interface/v1/heartbeat/webHeartBeat";
    private const string Heartbeat = "https://live-trace.bilibili.com" + HeartbeatPath;

    private const int DefaultHeartbeatSeconds = 60;
    private readonly LoginSession _session = account.Current;
    private readonly string _room = roomId.ToString(CultureInfo.InvariantCulture);
    private readonly string _referer = FormattableString.Invariant($"https://live.bilibili.com/{roomId}");

    internal async Task RunAsync(
        IProgress<string> progress,
        Func<TimeSpan, CancellationToken, Task> delay,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        Wbi? signer = _session.Signer;
        if (signer is null || !signer.IsFresh(DateTimeOffset.UtcNow))
        {
            RequireLogin(ct);
            (long UserId, Wbi Signer) refreshed = await account.RefreshSignerAsync(_session, ct).ConfigureAwait(false);
            if (refreshed.UserId != userId)
            {
                throw BilibiliException.FromCode(-101);
            }

            signer = refreshed.Signer;
        }

        await EnterAsync(signer, ct).ConfigureAwait(false);
        progress.Report($"房间 {_room} · 接口已受理进房请求，等待首次心跳");
        await KeepAliveAsync(progress, delay, ct).ConfigureAwait(false);
    }

    private string RequireLogin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string? csrf = _session.Get("bili_jct");
        if (_session != account.Current || !_session.IsSignedIn || string.IsNullOrWhiteSpace(csrf))
        {
            throw BilibiliException.FromCode(-101);
        }

        AccountApi.EnsureIdentity(_session, userId);
        return csrf;
    }

    private async Task EnterAsync(Wbi signer, CancellationToken ct)
    {
        RequireLogin(ct);
        // 网页先初始化当前用户在房间内的身份。这一步也可能触发进场，不能放进心跳循环。
        string userQuery = signer.Sign(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ("room_id", _room), ("from", "0"), ("not_mock_enter_effect", "1"), ("web_location", "0.0"));
        JsonElement user = await transport.RequestAsync(_session, RoomApi + "getInfoByUser?" + userQuery, ct, _referer)
            .ConfigureAwait(false);
        string csrf = RequireLogin(ct);
        JsonElement info = Field(AcceptedData(user), "info");
        if (Number(info, "uid") is not { } current)
        {
            throw BilibiliException.InvalidResponse();
        }

        if (current != userId)
        {
            throw BilibiliException.FromCode(-101);
        }

        // 初始化可能更新 Cookie。使用最新的令牌，房号按网页请求的数字类型发送。
        string entryQuery = signer.Sign(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ("csrf", csrf));
        string json = JsonSerializer.Serialize(new { room_id = roomId, platform = "pc" });
        JsonElement entry = await transport.RequestAsync(
            _session,
            RoomApi + "roomEntryAction?" + entryQuery,
            ct,
            _referer,
            new StringContent(json, Encoding.UTF8, "application/json")).ConfigureAwait(false);
        RequireLogin(ct);
        AcceptedData(entry);
    }

    private async Task KeepAliveAsync(
        IProgress<string> progress,
        Func<TimeSpan, CancellationToken, Task> delay,
        CancellationToken ct)
    {
        // 观看上报独立于弹幕连接。先等满一个周期，之后按服务端给出的间隔继续。
        int seconds = DefaultHeartbeatSeconds;
        while (true)
        {
            await delay(TimeSpan.FromSeconds(seconds), ct).ConfigureAwait(false);
            RequireLogin(ct);
            string body = FormattableString.Invariant($"{seconds}|{_room}|1|0");
            string hb = Uri.EscapeDataString(Convert.ToBase64String(Encoding.UTF8.GetBytes(body)));
            try
            {
                JsonElement reply = await transport.RequestAsync(_session, $"{Heartbeat}?hb={hb}&pf=web", ct, _referer)
                    .ConfigureAwait(false);
                RequireLogin(ct);
                long? next = Number(AcceptedData(reply), "next_interval");
                seconds = next is >= 15 and <= 3600 ? (int)next : DefaultHeartbeatSeconds;
                progress.Report($"房间 {_room} · {DateTime.Now:HH:mm:ss} 观看心跳成功");
            }
            catch (HttpRequestException)
            {
                RequireLogin(ct);
                progress.Report($"房间 {_room} 心跳未确认，{seconds} 秒后重试");
            }
        }
    }

    private static JsonElement AcceptedData(JsonElement reply)
    {
        JsonElement data = Field(reply, "data");
        if (Text(data, "v_voucher").Length > 0)
        {
            throw BilibiliException.FromCode(-352);
        }

        return data;
    }
}
