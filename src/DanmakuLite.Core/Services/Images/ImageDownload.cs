using System.Net;

namespace DanmakuLite.Services.Images;

internal static class ImageDownload
{
    internal static async Task<ImagePayload?> GetAsync(HttpClient client, Uri uri, CancellationToken token)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        CancellationToken ct = timeout.Token;
        using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);
        long? length = response.Content.Headers.ContentLength;
        if (response.StatusCode != HttpStatusCode.OK
            || length is <= 0 or > CdnImages.MaxBytes
            || response.Content.Headers.ContentType?.MediaType?.StartsWith(
                "image/",
                StringComparison.OrdinalIgnoreCase) != true)
        {
            return null;
        }

        byte[] bytes;
        if (length is { } size)
        {
            // 常见的定长响应直接读入最终缓冲区，避免复制整份图片。
            using Stream input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            bytes = new byte[size];
            await input.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
            if (await input.ReadAsync(bytes.AsMemory(0, 1), ct).ConfigureAwait(false) != 0)
            {
                return null;
            }
        }
        else
        {
            await response.Content.LoadIntoBufferAsync(CdnImages.MaxBytes, ct).ConfigureAwait(false);
            bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            if (bytes.Length is 0 or > CdnImages.MaxBytes)
            {
                return null;
            }
        }

        bool canStore = response.Headers.CacheControl is not ({ NoStore: true } or { NoCache: true }
            or { Private: true } or { MaxAge.Ticks: <= 0 });
        return new ImagePayload(bytes, fromDisk: false, canStore);
    }
}
