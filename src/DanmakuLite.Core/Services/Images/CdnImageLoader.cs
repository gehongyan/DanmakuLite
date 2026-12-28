using System.Runtime.InteropServices;

namespace DanmakuLite.Services.Images;

internal sealed class CdnImageLoader(HttpClient client, ImageDiskCache disk, TimeProvider? clock = null)
{
    private readonly ImageRequests<(ImageCacheKey Key, bool Refresh), ImagePayload> _requests = new();
    private readonly ImageFailures _failures = new(clock ?? TimeProvider.System);
    private readonly SemaphoreSlim _downloads = new(3, 3);
    private readonly SemaphoreSlim _decoders = new(3, 3);

    internal Task<long> ClearAsync(CancellationToken token)
    {
        Task<long> clearing = disk.ClearAsync(token);
        _requests.Clear();
        _failures.Clear();
        return clearing;
    }

    internal async Task<T?> FetchAsync<T>(
        Uri uri,
        Func<T?> cached,
        Func<Stream, T?> decode,
        CancellationToken token,
        bool avatar = false) where T : class
    {
        if (token.IsCancellationRequested || !uri.IsAbsoluteUri || CdnImages.ParseUrl(uri.AbsoluteUri) == null)
        {
            return null;
        }

        if (cached() is { } hit)
        {
            return hit;
        }

        long generation = disk.Generation;
        ImageCacheKey key = new(uri, avatar);
        if (_failures.IsRecent(key))
        {
            return null;
        }

        try
        {
            ImagePayload? payload = await LoadAsync(refresh: false).ConfigureAwait(false);
            if (payload == null || generation != disk.Generation)
            {
                return null;
            }

            if (cached() is { } ready)
            {
                return ready;
            }

            T? image = await DecodeAsync(payload, decode, token).ConfigureAwait(false);
            if (image == null && payload.FromDisk && generation == disk.Generation)
            {
                // 文件损坏时只重试一次。多个尺寸同时失败仍共用一份网络响应。
                payload = await LoadAsync(refresh: true).ConfigureAwait(false);
                if (payload == null)
                {
                    return null;
                }

                image = await DecodeAsync(payload, decode, token).ConfigureAwait(false);
            }

            if (image == null)
            {
                if (!token.IsCancellationRequested && generation == disk.Generation)
                {
                    _failures.Record(key);
                }
                return null;
            }

            // 解码完成后，原生位图在成功交付给控件前仍归这里所有。
            try
            {
                if (payload.TryReserveWrite())
                {
                    await disk.SaveAsync(key, payload.Bytes, generation, token).ConfigureAwait(false);
                }

                if (token.IsCancellationRequested || generation != disk.Generation)
                {
                    return null;
                }

                T result = image;
                image = null;
                return result;
            }
            finally
            {
                (image as IDisposable)?.Dispose();
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        Task<ImagePayload?> LoadAsync(bool refresh) => _requests.RunAsync(
            (key, refresh), ct => ReadAsync(uri, key, refresh, generation, ct), token);
    }

    private async Task<ImagePayload?> ReadAsync(
        Uri uri,
        ImageCacheKey key,
        bool refresh,
        long generation,
        CancellationToken token)
    {
        await _downloads.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (generation != disk.Generation || _failures.IsRecent(key))
            {
                return null;
            }

            if (!refresh && await disk.ReadAsync(key, generation, token).ConfigureAwait(false) is { } bytes)
            {
                return new ImagePayload(bytes, fromDisk: true, canStore: false);
            }

            ImagePayload? payload = await ImageDownload.GetAsync(client, uri, token).ConfigureAwait(false);
            if (payload != null)
            {
                return payload;
            }
        }
        catch (Exception error) when (error is IOException or HttpRequestException or OperationCanceledException
            or InvalidOperationException or NotSupportedException or FormatException or ArgumentException)
        {
            // 图片不可用时沿用文字后备，不记录 URL。只有真正的网络失败才需要冷却。
        }
        finally
        {
            _downloads.Release();
        }

        if (!token.IsCancellationRequested && generation == disk.Generation)
        {
            _failures.Record(key);
        }
        return null;
    }

    private async Task<T?> DecodeAsync<T>(
        ImagePayload payload,
        Func<Stream, T?> decode,
        CancellationToken token) where T : class
    {
        if (!Thread.CurrentThread.IsThreadPoolThread)
        {
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }

        // 解码不能在网络请求队尾等待，否则一屏图片要全部下载完才会出现第一张。
        await _decoders.WaitAsync(token).ConfigureAwait(false);
        try
        {
            using MemoryStream stream = new(payload.Bytes, writable: false);
            return decode(stream);
        }
        catch (Exception error) when (error is IOException or COMException or OverflowException
            or InvalidOperationException or NotSupportedException or FormatException or ArgumentException)
        {
            return null;
        }
        finally
        {
            _decoders.Release();
        }
    }
}
