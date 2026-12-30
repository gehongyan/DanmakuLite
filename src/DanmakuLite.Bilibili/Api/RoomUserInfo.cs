using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

// 发言配置和进房初始化来自同一份用户信息。读取配置本身不调用进房或观看心跳接口。
internal static class RoomUserInfo
{
    private const string Endpoint = BilibiliTransport.LiveApi + "/xlive/web-room/v1/index/getInfoByUser?";

    internal static async Task<ComposerProfile> ReadProfileAsync(
        BilibiliTransport transport,
        AccountApi account,
        LoginSession session,
        long roomId,
        long userId,
        CancellationToken ct,
        Wbi? entrySigner = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        CheckSession();
        string room = roomId.ToString(CultureInfo.InvariantCulture);
        // 两条路径都携带登录态。单独读取发送框配置时请求抑制进场效果，主动进房时才允许触发。
        string query = entrySigner == null
            ? $"room_id={room}&not_mock_enter_effect=1"
            : entrySigner.Sign(("room_id", room), ("from", "0"), ("not_mock_enter_effect", "0"),
                ("web_location", "0.0"));
        JsonElement reply = await transport.RequestAsync(session, Endpoint + query, ct,
            "https://live.bilibili.com/" + room).ConfigureAwait(false);
        CheckSession();
        JsonElement data = AcceptedData(reply);
        if (Number(Field(data, "info"), "uid") is not { } current)
        {
            throw BilibiliException.InvalidResponse();
        }

        if (current != userId)
        {
            throw BilibiliException.FromCode(-101);
        }

        JsonElement danmu = Field(Field(data, "property"), "danmu");
        int? length = Number(danmu, "length") is > 0 and <= int.MaxValue and var limit ? (int)limit : null;
        RoomMedals? medals = Field(data, "medal") is { ValueKind: JsonValueKind.Object } medal
            ? MedalReader.ReadRoom(medal) : null;
        return new ComposerProfile(length, DanmakuOptionsReader.ReadStyle(danmu, roomId), medals);

        void CheckSession()
        {
            ct.ThrowIfCancellationRequested();
            if (session != account.Current || !session.IsSignedIn)
            {
                throw BilibiliException.FromCode(-101);
            }

            AccountApi.EnsureIdentity(session, userId);
        }
    }

    internal static JsonElement AcceptedData(JsonElement reply)
    {
        JsonElement data = Field(reply, "data");
        if (Text(data, "v_voucher").Length > 0)
        {
            throw BilibiliException.FromCode(-352);
        }

        return data;
    }
}
