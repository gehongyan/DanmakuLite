using System.Net;
using System.Runtime.InteropServices;

namespace DanmakuLite.Services.Images;

internal static class CdnImages
{
    private const int MaxBytes = 2 * 1024 * 1024;
    private static readonly SemaphoreSlim Slots = new(3, 3);
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(4),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });

    internal static Uri? ParseUrl(string? value, bool upgradeHttp = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2048)
        {
            return null;
        }

        if (value.StartsWith("//", StringComparison.Ordinal))
        {
            value = "https:" + value;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
            || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.HostNameType != UriHostNameType.Dns)
        {
            return null;
        }

        if (!uri.IdnHost.EndsWith(".hdslb.com", StringComparison.OrdinalIgnoreCase)
            && !uri.IdnHost.EndsWith(".biliimg.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            return uri;
        }
        // 部分表情仍返回 HTTP 地址，只在通过 CDN 校验后升级，绝不发送明文请求。
        if (upgradeHttp && uri.Scheme == Uri.UriSchemeHttp)
        {
            return new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
        }

        return null;
    }

    internal static async Task<T?> FetchAsync<T>(Uri uri, Func<T?> cached, Func<Stream, T?> decode,
        CancellationToken token) where T : class
    {
        if (ParseUrl(uri.AbsoluteUri) == null)
        {
            return null;
        }
        try
        {
            await Slots.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return cached() ?? await DownloadAsync(uri, decode, token).ConfigureAwait(false);
            }
            finally
            {
                Slots.Release();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or IOException
            or NotSupportedException or FormatException or InvalidOperationException or ArgumentException
            or COMException or OverflowException)
        {
            // 下载或解码失败时保留文字，不记录图片地址。
            return null;
        }
    }

    private static async Task<T?> DownloadAsync<T>(Uri uri, Func<Stream, T?> decode, CancellationToken token)
        where T : class
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        CancellationToken ct = timeout.Token;
        using HttpResponseMessage response = await Client.GetAsync(
            uri,
            HttpCompletionOption.ResponseHeadersRead,
            ct)
            .ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK
            || response.Content.Headers.ContentLength is <= 0 or > MaxBytes
            || response.Content.Headers.ContentType?.MediaType?.StartsWith(
                "image/",
                StringComparison.OrdinalIgnoreCase) != true)
        {
            return null;
        }

        await response.Content.LoadIntoBufferAsync(MaxBytes, ct).ConfigureAwait(false);
        using Stream stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        // 网络读取同步完成时也不在 UI 线程解码，且整个解码过程都在流的有效期内。
        if (!Thread.CurrentThread.IsThreadPoolThread)
        {
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }

        ct.ThrowIfCancellationRequested();
        return decode(stream);
    }
}
