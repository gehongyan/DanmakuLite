using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Audio;
using DanmakuLite.Bilibili.Authentication;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Bilibili.Protocol;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

public sealed class BilibiliClient : IRoomDirectory, IDisposable
{
    private const string Passport = "https://passport.bilibili.com/x/passport-login/web/qrcode/";
    private const string Navigation = "https://api.bilibili.com/x/web-interface/nav";
    private const string LiveApi = "https://api.live.bilibili.com";
    private const string LiveLocation = "444.8";
    private const string Site = "https://www.bilibili.com/";

    private readonly BilibiliTransport _transport;
    private readonly RoomApi _rooms;
    private readonly LiveVoice _voice;
    private readonly Lock _loginLock = new();
    private volatile LoginSession _session = new();
    private LoginSession? _pending;
    private string? _pendingKey;

    public BilibiliClient() : this(null) { }

    internal BilibiliClient(HttpMessageHandler? handler)
    {
        _transport = new BilibiliTransport(handler);
        _rooms = new RoomApi(_transport);
        _voice = new LiveVoice(handler);
    }

    public string ExportSession() => _session.Export();

    public void ImportSession(string data) => ReplaceSession(LoginSession.Import(data));

    public void ClearSession() => ReplaceSession(new LoginSession());

    private void ReplaceSession(LoginSession session)
    {
        lock (_loginLock)
        {
            _pendingKey = null;
            _pending = null;
            _session = session;
        }
    }

    public async Task<QrLogin> CreateQrAsync(CancellationToken ct)
    {
        // An abandoned or delayed scan must not mutate an active account.
        var pending = new LoginSession();
        lock (_loginLock)
        {
            _pending = pending;
            _pendingKey = null;
        }

        var reply = await _transport.RequestAsync(pending, Passport + "generate", ct, Site).ConfigureAwait(false);
        var data = Field(reply, "data");
        var url = Text(data, "url");
        var key = Text(data, "qrcode_key");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Host is not ("passport.bilibili.com" or "account.bilibili.com") ||
            string.IsNullOrWhiteSpace(key))
            throw new BilibiliException(-1, "未取得有效的哔哩哔哩登录二维码。");

        lock (_loginLock)
        {
            ct.ThrowIfCancellationRequested();
            if (_pending != pending) throw new BilibiliException(86038, "二维码已失效，请刷新。");
            _pendingKey = key;
        }
        return new QrLogin(url, key);
    }

    public async Task<QrState> PollQrAsync(string key, CancellationToken ct)
    {
        LoginSession pending;
        lock (_loginLock)
        {
            if (_pending is null || _pendingKey is null || _pendingKey != key) return QrState.Expired;
            pending = _pending;
        }

        var reply = await _transport.RequestAsync(pending,
            Passport + "poll?qrcode_key=" + Uri.EscapeDataString(key), ct, Site).ConfigureAwait(false);
        var state = Number(Field(reply, "data"), "code") switch
        {
            86101 => QrState.Waiting,
            86090 => QrState.Scanned,
            86038 => QrState.Expired,
            0 => QrState.Confirmed,
            _ => throw BilibiliException.InvalidResponse()
        };

        lock (_loginLock)
        {
            ct.ThrowIfCancellationRequested();
            if (_pending != pending) return QrState.Expired;
            if (state == QrState.Confirmed)
            {
                if (!pending.IsSignedIn || string.IsNullOrEmpty(pending.Get("bili_jct")))
                    throw new BilibiliException(-101, "未取得有效登录信息，请重新扫码。");
                _session = pending;
            }

            if (state is QrState.Confirmed or QrState.Expired)
            {
                _pendingKey = null;
                _pending = null;
            }
        }
        return state;
    }

    public async Task<Account?> GetAccountAsync(CancellationToken ct)
    {
        var session = _session;
        var root = await _transport.RequestAsync(session, Navigation, ct, Site, allowGuest: true)
            .ConfigureAwait(false);
        if (Number(root, "code") == -101) return null;
        var profile = Field(root, "data");
        if (Field(profile, "isLogin").ValueKind == JsonValueKind.False) return null;
        var id = Number(profile, "mid") ?? 0;
        if (id <= 0 || !session.IsSignedIn) throw BilibiliException.InvalidResponse();
        EnsureIdentity(session, id);
        return new Account(id, Text(profile, "uname"), Avatar(profile));
    }

    public Task<Room> GetRoomAsync(long roomId, CancellationToken ct) =>
        _rooms.ResolveAsync(_session, roomId, ct);

    public Task<IReadOnlyDictionary<LiveEventKind, string>> GetRoomStatisticsAsync(long roomId,
        IReadOnlyCollection<LiveEventKind> missing, CancellationToken ct) =>
        RoomStatisticsApi.FetchAsync(_transport, roomId, missing, ct);

    public Task MaintainPresenceAsync(long roomId, long userId, IProgress<string> progress, CancellationToken ct) =>
        MaintainPresenceAsync(roomId, userId, progress, ct, Task.Delay);

    internal async Task MaintainPresenceAsync(long roomId, long userId, IProgress<string> progress, CancellationToken ct,
        Func<TimeSpan, CancellationToken, Task> delay)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        var session = _session;
        string RequireLogin()
        {
            ct.ThrowIfCancellationRequested();
            var csrf = session.Get("bili_jct");
            if (session != _session || !session.IsSignedIn || string.IsNullOrWhiteSpace(csrf))
                throw BilibiliException.FromCode(-101);
            EnsureIdentity(session, userId);
            return csrf;
        }

        var signer = session.Signer;
        if (signer is null || !signer.IsFresh(DateTimeOffset.UtcNow))
        {
            RequireLogin();
            var refreshed = await RefreshSignerAsync(session, ct).ConfigureAwait(false);
            if (refreshed.UserId != userId) throw BilibiliException.FromCode(-101);
            signer = refreshed.Signer;
        }
        await RoomPresence.RunAsync(_transport, session, signer, roomId, userId, progress, RequireLogin, delay, ct)
            .ConfigureAwait(false);
    }

    public async Task<RoomPage> SearchRoomsAsync(string keyword, int page, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyword);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ct.ThrowIfCancellationRequested();

        var session = _session;
        var signer = session.Signer;
        if (signer is null || !signer.IsFresh(DateTimeOffset.UtcNow))
            (_, signer) = await RefreshSignerAsync(session, ct).ConfigureAwait(false);

        if (session != _session) throw new BilibiliException(-101, "账号已切换，请重新搜索。");
        var result = await RoomSearchApi.FetchAsync(_transport, session, signer, keyword.Trim(), page, ct)
            .ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (session != _session) throw new BilibiliException(-101, "账号已切换，请重新搜索。");
        return result;
    }

    public Task<IReadOnlyList<Room>> GetLiveFollowingsAsync(CancellationToken ct) =>
        _rooms.OnAirAsync(_session, ct);

    public Task<RoomPage> GetFollowingPageAsync(int page, CancellationToken ct) =>
        _rooms.FollowingPageAsync(_session, page, ct);

    public IAsyncEnumerable<IReadOnlyList<Room>> GetFollowingsAsync(CancellationToken ct) =>
        _rooms.PagesAsync(_session, ct);

    private async Task<(long UserId, Wbi Signer)> RefreshSignerAsync(LoginSession session, CancellationToken ct)
    {
        var signedIn = session.IsSignedIn;
        var nav = await _transport.RequestAsync(session, Navigation, ct, Site, allowGuest: !signedIn)
            .ConfigureAwait(false);
        var profile = Field(nav, "data");
        var userId = Number(profile, "mid") ?? 0;
        if (signedIn && Field(profile, "isLogin").ValueKind == JsonValueKind.False)
            throw BilibiliException.FromCode(-101);
        if (signedIn) EnsureIdentity(session, userId);
        var signer = new Wbi(profile, DateTimeOffset.UtcNow);
        session.Signer = signer;
        return (userId, signer);
    }

    public async Task<DanmakuConnection> GetDanmakuConnectionAsync(long roomId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        var session = _session;
        var (userId, signer) = await RefreshSignerAsync(session, ct).ConfigureAwait(false);
        var query = signer.Sign(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ("id", roomId.ToString(CultureInfo.InvariantCulture)), ("type", "0"), ("web_location", LiveLocation));
        var reply = await _transport.RequestAsync(session, LiveApi + "/xlive/web-room/v1/index/getDanmuInfo?" + query,
            ct, $"https://live.bilibili.com/{roomId}").ConfigureAwait(false);
        var data = Field(reply, "data");
        var token = Text(data, "token");
        var hosts = Field(data, "host_list");
        if (string.IsNullOrWhiteSpace(token) || hosts.ValueKind != JsonValueKind.Array)
            throw BilibiliException.InvalidResponse();

        List<Uri> servers = [];
        foreach (var item in hosts.EnumerateArray())
        {
            var host = Text(item, "host");
            var port = Field(item, "wss_port").ValueKind == JsonValueKind.Undefined
                ? 443 : Number(item, "wss_port");
            if (port is not (>= 1 and <= 65535) || Uri.CheckHostName(host) != UriHostNameType.Dns ||
                !Uri.TryCreate($"wss://{host}:{port}/sub", UriKind.Absolute, out var server) ||
                !DanmakuConnection.IsChatServer(server)) continue;
            if (!servers.Contains(server)) servers.Add(server);
        }
        if (servers.Count == 0) throw new BilibiliException(-1, "未取得可用的弹幕服务器。");
        if (session != _session) throw new BilibiliException(-101, "账号已切换，请重新连接。");
        return new DanmakuConnection(roomId, userId, session.Get("buvid3"), token, servers);
    }

    public async Task StreamVoiceAsync(long roomId, Func<Stream, CancellationToken, Task> consumePcm,
        CancellationToken ct, string? ffmpegPath = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        ArgumentNullException.ThrowIfNull(consumePcm);
        ct.ThrowIfCancellationRequested();

        var session = _session;
        JsonElement reply;
        try
        {
            var signer = session.Signer;
            if (signer is null || !signer.IsFresh(DateTimeOffset.UtcNow))
                (_, signer) = await RefreshSignerAsync(session, ct).ConfigureAwait(false);

            var query = LiveVoice.PlayQuery(signer, roomId, LiveLocation);
            reply = await _transport.RequestAsync(session, LiveApi + "/xlive/web-room/v2/index/getRoomPlayInfo?" + query,
                ct, $"https://live.bilibili.com/{roomId}").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            throw new BilibiliException(-1, "未能获取直播间语音信息，请检查网络。");
        }
        if (session != _session) throw new BilibiliException(-101, "账号已切换，请重新开启语音转文字。");
        await _voice.StreamAsync(roomId, Field(reply, "data"), consumePcm, ct, ffmpegPath).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LiveEmoticon>> GetEmoticonsAsync(long roomId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        var session = _session;
        if (!session.IsSignedIn) throw BilibiliException.FromCode(-101);
        // 同一接口的 PC 列表缺少个人装扮与收藏集，移动端列表也包含通用和房间表情。
        var url = $"{LiveApi}/xlive/web-ucenter/v2/emoticon/GetEmoticons?platform=android&mobi_app=android&build=8500000&room_id={roomId}";
        var referer = $"https://live.bilibili.com/{roomId}";
        var reply = await _transport.RequestAsync(session, url, ct, referer)
            .ConfigureAwait(false);
        var items = LiveEmoticon.ReadList(Field(Field(reply, "data"), "data"), roomId, session.SessionKey);
        if (session == _session && session.IsSignedIn)
            await EmoticonPackages.ResolveNamesAsync(_transport, session, items, referer, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (session != _session || !session.IsSignedIn)
            throw new BilibiliException(-101, "账号已切换，请重新打开表情面板。");
        return items;
    }

    public Task SendAsync(long roomId, string message, CancellationToken ct) =>
        SendCoreAsync(roomId, message, null, ct);

    public Task SendEmoticonAsync(long roomId, LiveEmoticon emoticon, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(emoticon);
        return SendCoreAsync(roomId, emoticon.Unique, emoticon, ct);
    }

    private async Task SendCoreAsync(long roomId, string message, LiveEmoticon? emoticon, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        var session = _session;
        if (!session.IsSignedIn || string.IsNullOrWhiteSpace(session.Get("bili_jct")))
            throw BilibiliException.FromCode(-101);
        if (emoticon != null && (emoticon.RoomId != roomId || emoticon.SessionKey != session.SessionKey))
            throw new BilibiliException(-1, "直播间或账号已切换，请重新选择表情。");

        var signer = session.Signer;
        if (signer is null || !signer.IsFresh(DateTimeOffset.UtcNow))
            (_, signer) = await RefreshSignerAsync(session, ct).ConfigureAwait(false);

        // Navigation may rotate cookies or finish after the user has signed out.
        var csrf = session.Get("bili_jct");
        if (session != _session || !session.IsSignedIn || string.IsNullOrWhiteSpace(csrf))
            throw BilibiliException.FromCode(-101);

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var query = signer.Sign(timestamp, ("web_location", LiveLocation));
        var form = new Dictionary<string, string>
        {
            ["roomid"] = roomId.ToString(CultureInfo.InvariantCulture),
            ["msg"] = message,
            ["rnd"] = timestamp.ToString(CultureInfo.InvariantCulture),
            ["fontsize"] = "25",
            ["color"] = "16777215",
            ["mode"] = "1",
            ["bubble"] = "0",
            ["csrf"] = csrf,
            ["csrf_token"] = csrf
        };
        if (emoticon != null) form["dm_type"] = "1";

        var reply = await _transport.RequestAsync(session, LiveApi + "/msg/send?" + query, ct,
            $"https://live.bilibili.com/{roomId}", new FormUrlEncodedContent(form)).ConfigureAwait(false);
        // Some moderation responses carry a zero business code and a nonempty message.
        if (Text(reply, "message") is not ("" or "0" or "success" or "OK") ||
            Text(reply, "msg") is not ("" or "0" or "success" or "OK"))
            throw new BilibiliException(-1, "弹幕未获确认，请检查内容或直播间发言限制。");
    }

    private static void EnsureIdentity(LoginSession session, long id)
    {
        if (id <= 0 || long.TryParse(session.Get("DedeUserID"), out var expected) && expected != id)
            throw new BilibiliException(-101, "账号登录信息不一致，请重新扫码。");
    }

    public void Dispose()
    {
        ClearSession();
        _transport.Dispose();
    }
}
