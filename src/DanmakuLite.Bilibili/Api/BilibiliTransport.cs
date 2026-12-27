using System.Net;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal sealed class BilibiliTransport : IDisposable
{
    internal const string LiveApi = "https://api.live.bilibili.com";
    internal const string LiveLocation = "444.8";
    private const string LiveHome = "https://live.bilibili.com/";
    private readonly HttpClient _http;

    internal BilibiliTransport(HttpMessageHandler? handler)
    {
        _http = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 4 * 1024 * 1024
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("DanmakuLite/0.1 (Windows)");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    // 只读取公开页面的首屏数据。沿用 4 MiB 响应上限和禁止重定向的连接池，不收发登录 Cookie。
    internal async Task<byte[]> ReadPublicRoomAsync(long roomId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        using HttpRequestMessage request = new(HttpMethod.Get, $"https://live.bilibili.com/{roomId}");
        request.Headers.Accept.ParseAdd("text/html");
        using HttpResponseMessage response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    internal async Task<JsonElement> RequestAsync(LoginSession session, string url, CancellationToken ct,
        string referer = LiveHome, HttpContent? content = null, bool allowGuest = false)
    {
        using HttpRequestMessage request = new(content is null ? HttpMethod.Get : HttpMethod.Post, url);
        request.Content = content;
        if (request.RequestUri is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" } uri
            || uri.Host is not ("passport.bilibili.com" or "api.bilibili.com" or "api.live.bilibili.com")
            && !(uri.Host == "live-trace.bilibili.com"
                && uri.AbsolutePath == RoomPresence.HeartbeatPath
                && content == null))
        {
            throw new InvalidOperationException("不支持的哔哩哔哩接口地址。");
        }

        request.Headers.Referrer = new Uri(referer);
        string cookies = session.Cookies.GetCookieHeader(uri);
        if (cookies.Length != 0)
        {
            request.Headers.Add("Cookie", cookies);
        }

        if (content is not null)
        {
            request.Headers.Add("Origin", "https://live.bilibili.com");
        }

        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            if ((int)response.StatusCode >= 500)
            {
                throw new HttpRequestException("B 站服务暂时不可用。");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw BilibiliException.FromCode((int)response.StatusCode);
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using JsonDocument document = await JsonDocument.ParseAsync(stream, cancellationToken: ct)
                .ConfigureAwait(false);
            JsonElement root = document.RootElement;
            if (Number(root, "code") is not (>= int.MinValue and <= int.MaxValue and var code))
            {
                throw BilibiliException.InvalidResponse();
            }

            if (code != 0 && !(allowGuest && code == -101))
            {
                throw BilibiliException.FromCode((int)code);
            }

            if (response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? headers))
            {
                foreach (string header in headers)
                {
                    try
                    {
                        session.Cookies.SetCookies(uri, header);
                    }
                    catch (CookieException) { /* A rejected cookie must not leak into an exception. */ }
                }
            }

            return root.Clone();
        }
        catch (JsonException)
        {
            throw BilibiliException.InvalidResponse();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException("连接 B 站超时。");
        }
    }

    public void Dispose() => _http.Dispose();
}
