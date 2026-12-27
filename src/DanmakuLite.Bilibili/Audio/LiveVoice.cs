using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Audio;

internal sealed class LiveVoice(HttpMessageHandler? handler)
{
    internal static string PlayQuery(Wbi signer, long roomId, string location) =>
        signer.Sign(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ("room_id", roomId.ToString(CultureInfo.InvariantCulture)), ("web_location", location),
            ("protocol", "0"), ("format", "0"), ("codec", "0"), ("platform", "web"),
            ("qn", "80"), ("only_audio", "1"), ("supported_drms", "0"));

    internal async Task StreamAsync(long roomId, JsonElement data, Func<Stream, CancellationToken, Task> consumePcm,
        string? ffmpegPath, CancellationToken ct)
    {
        Uri[] sources = Sources(data, roomId).Distinct().Take(3).ToArray();
        if (sources.Length == 0)
        {
            throw new BilibiliException(-1, "当前直播间没有可用的语音流。");
        }

        ct.ThrowIfCancellationRequested();
        FfmpegDecoder decoder = new(ffmpegPath);

        // The media connection must not inherit the account's cookies, even after a redirect.
        using HttpClient media = handler is null
            ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
            : new HttpClient(handler, disposeHandler: false);
        media.Timeout = TimeSpan.FromSeconds(10);
        media.DefaultRequestHeaders.UserAgent.ParseAdd("DanmakuLite/0.1 (Windows)");
        media.DefaultRequestHeaders.Referrer = new Uri($"https://live.bilibili.com/{roomId}");
        using HttpResponseMessage response = await OpenAsync(media, sources, ct).ConfigureAwait(false);
        await using Stream input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await decoder.RunAsync(input, consumePcm, ct).ConfigureAwait(false);
    }

    private static async Task<HttpResponseMessage> OpenAsync(HttpClient client, Uri[] sources, CancellationToken ct)
    {
        foreach (Uri source in sources)
        {
            try
            {
                HttpResponseMessage response = await client.GetAsync(
                    source,
                    HttpCompletionOption.ResponseHeadersRead,
                    ct)
                    .ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return response;
                }

                response.Dispose();
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
            {
                ct.ThrowIfCancellationRequested();
                // Try a different approved host. Network errors can contain a signed CDN URL.
            }
        }
        throw new BilibiliException(-1, "直播间语音连接失败，请稍后重试。");
    }

    internal static IEnumerable<Uri> Sources(JsonElement data, long roomId)
    {
        if (Number(data, "room_id") != roomId || Number(data, "live_status") != 1
            || Enabled(data, "encrypted") || Enabled(data, "is_hidden") || Enabled(data, "is_locked"))
        {
            yield break;
        }

        JsonElement play = Field(Field(data, "playurl_info"), "playurl");
        foreach (JsonElement stream in Items(play, "stream"))
        {
            if (Text(stream, "protocol_name") != "http_stream")
            {
                continue;
            }

            foreach (JsonElement format in Items(stream, "format"))
            {
                if (Text(format, "format_name") != "flv")
                {
                    continue;
                }

                foreach (JsonElement codec in Items(format, "codec").OrderBy(c =>
                    Number(c, "current_qn") ?? long.MaxValue))
                {
                    if (Enabled(codec, "drm_tech_type") || Enabled(codec, "is_drm"))
                    {
                        continue;
                    }

                    string path = Text(codec, "base_url");
                    foreach (JsonElement endpoint in Items(codec, "url_info"))
                    {
                        if (MediaUri(Text(endpoint, "host"), path, Text(endpoint, "extra")) is { } uri)
                        {
                            yield return uri;
                        }
                    }
                }
            }
        }

        static bool Enabled(JsonElement item, string key) =>
            Field(item, key).ValueKind == JsonValueKind.True || Number(item, key) > 0;

        static IEnumerable<JsonElement> Items(JsonElement item, string key) =>
            Field(item, key) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : [];
    }

    private static Uri? MediaUri(string host, string path, string extra)
    {
        if (!Uri.TryCreate(host, UriKind.Absolute, out Uri? origin) || origin.Scheme != Uri.UriSchemeHttps
            || !origin.IsDefaultPort || origin.UserInfo.Length != 0 || origin.PathAndQuery != "/"
            || origin.Fragment.Length != 0 || origin.HostNameType != UriHostNameType.Dns
            || !(origin.IdnHost.EndsWith(".bilivideo.com", StringComparison.OrdinalIgnoreCase)
              || origin.IdnHost.EndsWith(".bilivideo.cn", StringComparison.OrdinalIgnoreCase))
            || !path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.Contains('\\'))
        {
            return null;
        }

        // The API may place the question mark in either base_url or extra.
        string suffix = path.EndsWith('?') ? extra.TrimStart('?') : extra;
        if (suffix.Length > 0 && !path.Contains('?') && !suffix.StartsWith('?'))
        {
            suffix = "?" + suffix;
        }

        return Uri.TryCreate(origin, path + suffix, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps
               && uri.Host == origin.Host && uri.IsDefaultPort && uri.UserInfo.Length == 0
               && uri.Fragment.Length == 0 && uri.AbsolutePath.EndsWith(".flv", StringComparison.OrdinalIgnoreCase)
            ? uri : null;
    }
}
