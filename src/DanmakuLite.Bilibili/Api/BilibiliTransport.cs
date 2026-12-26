using System.Net;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal sealed class BilibiliTransport : IDisposable
{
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

    internal async Task<JsonElement> RequestAsync(LoginSession session, string url, CancellationToken ct,
        string referer = LiveHome, IReadOnlyDictionary<string, string>? form = null, bool allowGuest = false)
    {
        using var request = new HttpRequestMessage(form is null ? HttpMethod.Get : HttpMethod.Post, url);
        var uri = request.RequestUri!;
        if (uri.Scheme != "https" || !uri.IsDefaultPort ||
            uri.Host is not ("passport.bilibili.com" or "api.bilibili.com" or "api.live.bilibili.com") &&
            !(uri.Host == "live-trace.bilibili.com" && uri.AbsolutePath == RoomPresence.HeartbeatPath && form == null))
            throw new InvalidOperationException("不支持的哔哩哔哩接口地址。");

        request.Headers.Referrer = new Uri(referer);
        var cookies = session.Cookies.GetCookieHeader(uri);
        if (cookies.Length != 0) request.Headers.Add("Cookie", cookies);
        if (form is not null)
        {
            request.Headers.Add("Origin", "https://live.bilibili.com");
            request.Content = new FormUrlEncodedContent(form);
        }

        try
        {
            using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            if ((int)response.StatusCode >= 500) throw new HttpRequestException("B 站服务暂时不可用。");
            if (!response.IsSuccessStatusCode)
                throw BilibiliException.FromCode((int)response.StatusCode);

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = document.RootElement;
            if (Number(root, "code") is not (>= int.MinValue and <= int.MaxValue and var code))
                throw BilibiliException.InvalidResponse();
            if (code != 0 && !(allowGuest && code == -101))
                throw BilibiliException.FromCode((int)code);

            if (response.Headers.TryGetValues("Set-Cookie", out var headers))
            {
                foreach (var header in headers)
                {
                    try { session.Cookies.SetCookies(uri, header); }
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
