using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

namespace DanmakuLite.Bilibili.Authentication;

internal sealed class LoginSession
{
    private static readonly Uri LiveEndpoint = new("https://api.live.bilibili.com/");

    private static readonly string[] CookieNames =
        ["SESSDATA", "bili_jct", "DedeUserID", "DedeUserID__ckMd5", "buvid3", "buvid4"];

    internal CookieContainer Cookies { get; } = new();
    // 表情只保存这个标识，切换账号后不会引用旧会话中的凭据。
    internal object SessionKey { get; } = new();
    internal ConcurrentDictionary<long, string> EmoticonPackageNames { get; } = new();
    internal volatile Wbi? Signer;

    internal string? Get(string name) => Cookies.GetCookies(LiveEndpoint)[name]?.Value;

    internal bool IsSignedIn => !string.IsNullOrWhiteSpace(Get("SESSDATA"));

    internal string Export()
    {
        if (!IsSignedIn)
        {
            return string.Empty;
        }

        CookieCollection cookies = Cookies.GetCookies(LiveEndpoint);
        IEnumerable<SessionCookie> values = CookieNames.Select(name => cookies[name]).OfType<Cookie>()
            .Select(c => new SessionCookie(c.Name, c.Value,
                c.Expires == DateTime.MinValue ? null : c.Expires.ToUniversalTime()));
        return JsonSerializer.Serialize(values);
    }

    internal static LoginSession Import(string data)
    {
        LoginSession session = new();
        if (string.IsNullOrEmpty(data))
        {
            return session;
        }

        const string error = "保存的登录信息无效，请重新扫码。";
        if (data.Length > 65536)
        {
            throw new InvalidDataException(error);
        }

        try
        {
            SessionCookie?[]? cookies = JsonSerializer.Deserialize<SessionCookie?[]>(data);
            if (cookies is null || cookies.Length > CookieNames.Length)
            {
                throw new InvalidDataException(error);
            }

            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (SessionCookie? item in cookies)
            {
                if (item is null || !CookieNames.Contains(item.Name) || !seen.Add(item.Name)
                    || string.IsNullOrWhiteSpace(item.Value) || item.Value.Any(char.IsControl))
                {
                    throw new InvalidDataException(error);
                }

                if (item.ExpiresUtc <= DateTime.UtcNow)
                {
                    continue;
                }

                Cookie cookie = new(item.Name, item.Value, "/", ".bilibili.com") { Secure = true };
                if (item.ExpiresUtc is { } expires)
                {
                    cookie.Expires = expires;
                }

                session.Cookies.Add(cookie);
            }

            return session.IsSignedIn ? session : new LoginSession();
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or CookieException)
        {
            // Do not retain parser exceptions that may contain cookie values.
            throw new InvalidDataException(error);
        }
    }
}
