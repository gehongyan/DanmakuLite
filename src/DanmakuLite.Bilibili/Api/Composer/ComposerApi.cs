using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using DanmakuLite.Bilibili.Messages;
using static DanmakuLite.Bilibili.Api.BilibiliTransport;

namespace DanmakuLite.Bilibili.Api;

internal sealed class ComposerApi(BilibiliTransport transport, AccountApi account, TimeProvider clock) : IComposerApi
{
    private const string Medals = "/xlive/app-ucenter/v1/fansMedal/";
    private const string Preferences = "/xlive/web-ucenter/v1/labs/ConfigPlugs";
    private const string WallPage = "https://live.bilibili.com/p/html/live-fansmedal-wall/";
    private const string Style = "/xlive/web-room/v1/dM/";
    private const string LikeReport = "/xlive/app-ucenter/v1/like_info_v3/like/likeReportV3";
    private volatile CachedLikePolicy? _policy;

    public async Task<MedalPage> GetMedalsAsync(ComposerTarget target, MedalCursor cursor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cursor.Page);
        string query = $"target_id={Id(target.AnchorId)}&source=1&page={Id(cursor.Page)}"
            + $"&page_size={MedalReader.PageSize}";
        if (cursor.LightStatus is { } status)
        {
            query += $"&light_status={Id(status)}";
        }

        JsonElement data = await ReadAsync(target, $"{Medals}panel?{query}", ct).ConfigureAwait(false);
        return MedalReader.ReadPage(data, target.UserId, cursor);
    }

    public async Task<bool> PrefersRoomMedalAsync(ComposerTarget target, CancellationToken ct)
    {
        JsonElement data = await ReadAsync(target, Preferences, ct).ConfigureAwait(false);
        return MedalReader.PrefersRoomMedal(data, target);
    }

    public async Task<RoomMedals> GetRoomMedalsAsync(ComposerTarget target, CancellationToken ct)
    {
        // user_medal_info 可能把强制展示的本房灯牌也当成佩戴结果。
        // 复用静默进房资料，分别读取 curr_show 和 curr_weared_v2 的主播编号。
        LoginSession session = RequireSession(target, ct);
        ComposerProfile profile = await RoomUserInfo.ReadProfileAsync(
            transport, account, session, target.RoomId, target.UserId, ct).ConfigureAwait(false);
        return profile.Medals ?? throw BilibiliException.InvalidResponse();
    }

    public Task SetMedalAsync(ComposerTarget target, long medalId, bool wear, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(medalId);
        string action = wear ? "wear" : "take_off";
        return PostAsync(target, Medals + action, new()
        {
            ["medal_id"] = Id(medalId),
            ["target_id"] = "0"
        }, ct, referer: WallPage);
    }

    public async Task<DanmakuOptions> GetOptionsAsync(ComposerTarget target, CancellationToken ct)
    {
        string url = $"{Style}GetDMConfigByGroup?room_id={Id(target.RoomId)}";
        return DanmakuOptionsReader.Read(await ReadAsync(target, url, ct).ConfigureAwait(false));
    }

    public Task SetColorAsync(ComposerTarget target, int color, CancellationToken ct)
    {
        if (color is < 0 or > 0xffffff)
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }

        return SetStyleAsync(target, "color", $"0x{color:x6}", ct);
    }

    public Task SetModeAsync(ComposerTarget target, int mode, CancellationToken ct)
    {
        if (mode is not (1 or 4 or 5))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        return SetStyleAsync(target, "mode", Id(mode), ct);
    }

    private Task SetStyleAsync(ComposerTarget target, string name, string value, CancellationToken ct) =>
        PostAsync(target, Style + "AjaxSetConfig", new()
        {
            ["room_id"] = Id(target.RoomId),
            [name] = value
        }, ct);

    internal void RememberPolicy(long roomId, LikePolicy policy) =>
        _policy = new CachedLikePolicy(roomId, policy, clock.GetTimestamp());

    public async Task<LikePolicy> GetLikePolicyAsync(ComposerTarget target, CancellationToken ct)
    {
        LoginSession session = RequireSession(target, ct);
        if (_policy is { } cached && cached.RoomId == target.RoomId
            && clock.GetElapsedTime(cached.Timestamp) < TimeSpan.FromMinutes(5))
        {
            return cached.Policy;
        }

        // 统计栏未读取过房间信息时，第一次手动点赞才补取按钮权限。
        LikePolicy? current = null;
        await RoomStatisticsApi.FetchAsync(transport, target.RoomId, [LiveEventKind.LikeCount], ct,
            policy => current = policy).ConfigureAwait(false);
        CheckSession(session, target, ct);
        if (current == null)
        {
            throw new BilibiliException(-1, "暂时无法确认直播间点赞权限，请稍后再试。");
        }

        RememberPolicy(target.RoomId, current);
        return current;
    }

    public Task LikeAsync(ComposerTarget target, int clicks, CancellationToken ct)
    {
        if (clicks is < 1 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(clicks));
        }

        return PostAsync(target, LikeReport, new()
        {
            ["room_id"] = Id(target.RoomId),
            ["anchor_id"] = Id(target.AnchorId),
            ["uid"] = Id(target.UserId),
            ["click_time"] = Id(clicks)
        }, ct, sign: true);
    }

    private async Task<JsonElement> ReadAsync(ComposerTarget target, string path, CancellationToken ct)
    {
        LoginSession session = RequireSession(target, ct);
        JsonElement reply = await transport.RequestAsync(session, LiveApi + path, ct,
            RoomUrl(target)).ConfigureAwait(false);
        CheckSession(session, target, ct);
        return RoomUserInfo.AcceptedData(reply);
    }

    private async Task PostAsync(ComposerTarget target, string path, Dictionary<string, string> form,
        CancellationToken ct, string? referer = null, bool sign = false)
    {
        LoginSession session = RequireSession(target, ct);
        if (sign)
        {
            Wbi signer = await account.GetSignerAsync(session, ct).ConfigureAwait(false);
            path += "?" + signer.Sign(("web_location", LiveLocation));
        }

        CheckSession(session, target, ct);
        string? csrf = session.Get("bili_jct");
        if (string.IsNullOrWhiteSpace(csrf))
        {
            throw BilibiliException.FromCode(-101);
        }

        form["csrf"] = form["csrf_token"] = csrf;
        JsonElement reply = await transport.RequestAsync(session, LiveApi + path, ct,
            referer ?? RoomUrl(target), new FormUrlEncodedContent(form)).ConfigureAwait(false);
        CheckSession(session, target, ct);
        RoomUserInfo.AcceptedData(reply);
    }

    private LoginSession RequireSession(ComposerTarget target, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(target.RoomId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(target.AnchorId);
        LoginSession session = account.Current;
        CheckSession(session, target, ct);
        return session;
    }

    private void CheckSession(LoginSession session, ComposerTarget target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (account.Current != session || !session.IsSignedIn)
        {
            throw BilibiliException.FromCode(-101);
        }

        AccountApi.EnsureIdentity(session, target.UserId);
    }

    private static string Id(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static string RoomUrl(ComposerTarget target) => "https://live.bilibili.com/" + Id(target.RoomId);
}
