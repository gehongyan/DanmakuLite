using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using DanmakuLite.Bilibili.Protocol;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Api.BilibiliTransport;

namespace DanmakuLite.Bilibili.Api;

internal sealed class DanmakuApi(BilibiliTransport transport, AccountApi account)
{
    internal async Task<DanmakuConnection> GetDanmakuConnectionAsync(long roomId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        LoginSession session = account.Current;
        (long userId, Wbi signer) = await account.RefreshSignerAsync(session, ct).ConfigureAwait(false);
        string query = signer.Sign(
            ("id", roomId.ToString(CultureInfo.InvariantCulture)), ("type", "0"), ("web_location", LiveLocation));
        JsonElement reply = await transport.RequestAsync(
            session,
            LiveApi + "/xlive/web-room/v1/index/getDanmuInfo?" + query,
            ct, $"https://live.bilibili.com/{roomId}").ConfigureAwait(false);
        JsonElement data = Field(reply, "data");
        string token = Text(data, "token");
        JsonElement hosts = Field(data, "host_list");
        if (string.IsNullOrWhiteSpace(token) || hosts.ValueKind != JsonValueKind.Array)
        {
            throw BilibiliException.InvalidResponse();
        }

        List<Uri> servers = [];
        foreach (JsonElement item in hosts.EnumerateArray())
        {
            string host = Text(item, "host");
            long? port = Field(item, "wss_port").ValueKind == JsonValueKind.Undefined
                ? 443 : Number(item, "wss_port");
            if (port is not (>= 1 and <= 65535) || Uri.CheckHostName(host) != UriHostNameType.Dns
                || !Uri.TryCreate($"wss://{host}:{port}/sub", UriKind.Absolute, out Uri? server)
                || !DanmakuConnection.IsChatServer(server))
            {
                continue;
            }

            if (!servers.Contains(server))
            {
                servers.Add(server);
            }
        }
        if (servers.Count == 0)
        {
            throw new BilibiliException(-1, "未取得可用的弹幕服务器。");
        }

        if (session != account.Current)
        {
            throw new BilibiliException(-101, "账号已切换，请重新连接。");
        }

        return new DanmakuConnection(roomId, userId, session.Get("buvid3"), token, servers);
    }

    internal async Task<IReadOnlyList<LiveEmoticon>> GetEmoticonsAsync(long roomId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        LoginSession session = account.Current;
        if (!session.IsSignedIn)
        {
            throw BilibiliException.FromCode(-101);
        }
        // 同一接口的 PC 列表缺少个人装扮与收藏集，移动端列表也包含通用和房间表情。
        string url = $"{LiveApi}/xlive/web-ucenter/v2/emoticon/GetEmoticons"
            + $"?platform=android&mobi_app=android&build=8500000&room_id={roomId}";
        string referer = $"https://live.bilibili.com/{roomId}";
        JsonElement reply = await transport.RequestAsync(session, url, ct, referer)
            .ConfigureAwait(false);
        IReadOnlyList<LiveEmoticon> items = LiveEmoticon.ReadList(
            Field(Field(reply, "data"), "data"),
            roomId,
            session.SessionKey);
        if (session == account.Current && session.IsSignedIn)
        {
            await EmoticonPackages.ResolveNamesAsync(transport, session, items, referer, ct).ConfigureAwait(false);
        }

        ct.ThrowIfCancellationRequested();
        if (session != account.Current || !session.IsSignedIn)
        {
            throw new BilibiliException(-101, "账号已切换，请重新打开表情面板。");
        }

        return items;
    }

    internal async Task SendAsync(long roomId, string message, LiveEmoticon? emoticon, DanmakuStyle style,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(style);
        LoginSession session = account.Current;
        if (!session.IsSignedIn || string.IsNullOrWhiteSpace(session.Get("bili_jct")))
        {
            throw BilibiliException.FromCode(-101);
        }

        if (emoticon != null && (emoticon.RoomId != roomId || emoticon.SessionKey != session.SessionKey))
        {
            throw new BilibiliException(-1, "直播间或账号已切换，请重新选择表情。");
        }

        Wbi signer = await account.GetSignerAsync(session, ct).ConfigureAwait(false);

        // 请求导航数据期间可能已轮换 Cookie 或切换账号，发送前重新读取令牌。
        string? csrf = session.Get("bili_jct");
        if (session != account.Current || !session.IsSignedIn || string.IsNullOrWhiteSpace(csrf))
        {
            throw BilibiliException.FromCode(-101);
        }

        string query = signer.Sign(out long timestamp, ("web_location", LiveLocation));
        Dictionary<string, string> form = new()
        {
            ["roomid"] = roomId.ToString(CultureInfo.InvariantCulture),
            ["msg"] = message,
            ["rnd"] = timestamp.ToString(CultureInfo.InvariantCulture),
            ["fontsize"] = "25",
            ["color"] = style.Color.ToString(CultureInfo.InvariantCulture),
            ["mode"] = style.Mode.ToString(CultureInfo.InvariantCulture),
            ["bubble"] = "0",
            ["csrf"] = csrf,
            ["csrf_token"] = csrf
        };
        if (emoticon != null)
        {
            form["dm_type"] = "1";
        }

        JsonElement reply = await transport.RequestAsync(session, LiveApi + "/msg/send?" + query, ct,
            $"https://live.bilibili.com/{roomId}", new FormUrlEncodedContent(form)).ConfigureAwait(false);
        // 风控响应有时仍为零返回码，需要同时检查两个消息字段。
        if (Text(reply, "message") is not ("" or "0" or "success" or "OK")
            || Text(reply, "msg") is not ("" or "0" or "success" or "OK"))
        {
            throw new BilibiliException(-1, "弹幕未获确认，请检查内容或直播间发言限制。");
        }
    }
}
