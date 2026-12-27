using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Api.BilibiliTransport;

namespace DanmakuLite.Bilibili.Api;

internal sealed class RoomRankApi(BilibiliTransport transport, AccountApi account)
{
    private const string Audience = LiveApi + "/xlive/general-interface/v1/rank/queryContributionRank?";
    private const string Guards = LiveApi + "/xlive/app-room/v2/guardTab/topListNew?";

    internal async Task<RoomRankPage> FetchAsync(
        long roomId,
        long anchorId,
        RoomRankKind kind,
        int page,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(anchorId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ct.ThrowIfCancellationRequested();

        LoginSession session = account.Current;
        string url;
        if (kind == RoomRankKind.Audience)
        {
            // 网页只请求在线榜的第一屏。count 是房间人数，不能据此推算剩余页数。
            ArgumentOutOfRangeException.ThrowIfNotEqual(page, 1);
            Wbi signer = await account.GetSignerAsync(session, ct).ConfigureAwait(false);
            EnsureCurrent(session, ct);
            url = Audience + signer.Sign(
                ("ruid", anchorId.ToString(CultureInfo.InvariantCulture)),
                ("room_id", roomId.ToString(CultureInfo.InvariantCulture)),
                ("page", "1"),
                ("page_size", "100"),
                ("type", "online_rank"),
                ("switch", "contribution_rank"),
                ("platform", "web"),
                ("web_location", LiveLocation));
        }
        else
        {
            int type = kind switch
            {
                RoomRankKind.GuardWeekly => 4,
                RoomRankKind.GuardMonthly => 3,
                RoomRankKind.GuardAccompany => 5,
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            url = Guards + FormattableString.Invariant(
                $"roomid={roomId}&page={page}&ruid={anchorId}&page_size=20&typ={type}&platform=web");
        }

        JsonElement root = await transport.RequestAsync(session, url, ct, $"https://live.bilibili.com/{roomId}")
            .ConfigureAwait(false);
        EnsureCurrent(session, ct);
        return RoomRankReader.Read(Field(root, "data"), kind, page);
    }

    private void EnsureCurrent(LoginSession session, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (session != account.Current)
        {
            throw new BilibiliException(-101, "账号已切换，请重新打开榜单。");
        }
    }
}
