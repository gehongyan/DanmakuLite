using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

// 扫码过程使用独立的临时会话。刷新二维码、切换账号和轮询完成都在同一把锁内提交状态。
internal sealed class AccountApi(BilibiliTransport transport)
{
    private const string Passport = "https://passport.bilibili.com/x/passport-login/web/qrcode/";
    private const string Navigation = "https://api.bilibili.com/x/web-interface/nav";
    private const string Site = "https://www.bilibili.com/";

    private readonly Lock _loginLock = new();
    private volatile LoginSession _session = new();
    private LoginSession? _pending;
    private string? _pendingKey;

    internal LoginSession Current => _session;

    internal void ReplaceSession(LoginSession session)
    {
        lock (_loginLock)
        {
            _pendingKey = null;
            _pending = null;
            _session = session;
        }
    }

    internal async Task<QrLogin> CreateQrAsync(CancellationToken ct)
    {
        LoginSession pending = new();
        lock (_loginLock)
        {
            _pending = pending;
            _pendingKey = null;
        }

        JsonElement reply = await transport.RequestAsync(pending, Passport + "generate", ct, Site)
            .ConfigureAwait(false);
        JsonElement data = Field(reply, "data");
        string url = Text(data, "url");
        string key = Text(data, "qrcode_key");
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort
            || uri.UserInfo.Length != 0
            || uri.Host is not ("passport.bilibili.com" or "account.bilibili.com") ||
            string.IsNullOrWhiteSpace(key))
        {
            throw new BilibiliException(-1, "未取得有效的哔哩哔哩登录二维码。");
        }

        lock (_loginLock)
        {
            ct.ThrowIfCancellationRequested();
            if (_pending != pending)
            {
                throw new BilibiliException(86038, "二维码已失效，请刷新。");
            }

            _pendingKey = key;
        }
        return new QrLogin(url, key);
    }

    internal async Task<QrState> PollQrAsync(string key, CancellationToken ct)
    {
        LoginSession pending;
        lock (_loginLock)
        {
            if (_pending is null || _pendingKey is null || _pendingKey != key)
            {
                return QrState.Expired;
            }

            pending = _pending;
        }

        JsonElement reply = await transport.RequestAsync(pending,
            Passport + "poll?qrcode_key=" + Uri.EscapeDataString(key), ct, Site).ConfigureAwait(false);
        QrState state = Number(Field(reply, "data"), "code") switch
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
            if (_pending != pending)
            {
                return QrState.Expired;
            }

            if (state == QrState.Confirmed)
            {
                if (!pending.IsSignedIn || string.IsNullOrEmpty(pending.Get("bili_jct")))
                {
                    throw new BilibiliException(-101, "未取得有效登录信息，请重新扫码。");
                }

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

    internal async Task<Account?> GetAccountAsync(CancellationToken ct)
    {
        LoginSession session = _session;
        JsonElement root = await transport.RequestAsync(session, Navigation, ct, Site, allowGuest: true)
            .ConfigureAwait(false);
        if (Number(root, "code") == -101)
        {
            return null;
        }

        JsonElement profile = Field(root, "data");
        if (Field(profile, "isLogin").ValueKind == JsonValueKind.False)
        {
            return null;
        }

        long id = Number(profile, "mid") ?? 0;
        if (id <= 0 || !session.IsSignedIn)
        {
            throw BilibiliException.InvalidResponse();
        }

        EnsureIdentity(session, id);
        return new Account(id, Text(profile, "uname"), Avatar(profile));
    }

    internal async ValueTask<Wbi> GetSignerAsync(LoginSession session, CancellationToken ct)
    {
        Wbi? signer = session.Signer;
        if (signer != null && signer.IsFresh(DateTimeOffset.UtcNow))
        {
            return signer;
        }

        return (await RefreshSignerAsync(session, ct).ConfigureAwait(false)).Signer;
    }

    internal async Task<(long UserId, Wbi Signer)> RefreshSignerAsync(LoginSession session, CancellationToken ct)
    {
        bool signedIn = session.IsSignedIn;
        JsonElement nav = await transport.RequestAsync(session, Navigation, ct, Site, allowGuest: !signedIn)
            .ConfigureAwait(false);
        JsonElement profile = Field(nav, "data");
        long userId = Number(profile, "mid") ?? 0;
        if (signedIn && Field(profile, "isLogin").ValueKind == JsonValueKind.False)
        {
            throw BilibiliException.FromCode(-101);
        }

        if (signedIn)
        {
            EnsureIdentity(session, userId);
        }

        Wbi signer = new(profile, DateTimeOffset.UtcNow);
        session.Signer = signer;
        return (userId, signer);
    }

    internal static void EnsureIdentity(LoginSession session, long id)
    {
        if (id <= 0 || long.TryParse(session.Get("DedeUserID"), out long expected) && expected != id)
        {
            throw new BilibiliException(-101, "账号登录信息不一致，请重新扫码。");
        }
    }
}
