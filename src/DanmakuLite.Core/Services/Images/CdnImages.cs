namespace DanmakuLite.Services.Images;

internal static class CdnImages
{
    internal const int MaxBytes = 2 * 1024 * 1024;
    private static readonly ImageDiskCache Disk = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DanmakuLite"));
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(4),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });

    private static readonly CdnImageLoader Loader = new(Client, Disk);

    // 设置页在 UI 线程清理控件持有的缓存，确保可见图片安全脱离索引，再清理共享请求和磁盘。
    internal static event Action? CacheCleared;

    internal static Task<long> GetCacheSizeAsync(CancellationToken token = default) => Disk.GetSizeAsync(token);

    internal static Task<long> ClearCacheAsync(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        CacheCleared?.Invoke();
        return Loader.ClearAsync(token);
    }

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

    internal static Task<T?> FetchAsync<T>(
        Uri uri,
        Func<T?> cached,
        Func<Stream, T?> decode,
        CancellationToken token,
        bool avatar = false) where T : class => Loader.FetchAsync(uri, cached, decode, token, avatar);
}
