using System.IO;
using System.Net.Http;
using System.Reflection;

namespace DanmakuLite.Updates;

internal sealed class UpdateClient(
    HttpMessageHandler handler,
    string? verificationKey = null,
    string? cacheFolder = null) : IDisposable
{
    private const string Oss = "https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/";
    private const string GitHub = AppVersion.RepositoryUrl + "/releases/";
    private readonly HttpClient _client = new(handler);
    private static readonly Lazy<string> PublicKey = new(() => ReadPublicKey(typeof(UpdateClient).Assembly));

    internal UpdateClient() : this(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(6),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    {
    }

    internal static string ReadPublicKey(Assembly assembly)
    {
        using Stream stream = assembly.GetManifestResourceStream("DanmakuLite.UpdateKey")
            ?? throw new InvalidOperationException("缺少更新验签公钥，已停止更新。");
        using StreamReader reader = new(stream);
        string key = reader.ReadToEnd().Trim();
        if (key.Length == 0)
        {
            throw new InvalidOperationException("更新验签公钥为空，已停止更新。");
        }

        return key;
    }

    internal Task<UpdateRelease?> CheckAsync(
        UpdateSource source,
        UpdateChannel? switchTo,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        UpdateChannel target = switchTo ?? UpdateChannel.Current;
        return Feed(source).CheckAsync(AppVersion.Current, token, target, target != UpdateChannel.Current);
    }

    internal static UpdateArtifact Choose(UpdateRelease update) =>
        update.Select(AppVersion.Current, UpdateChannel.Current,
            update.Deltas.Count > 0 && InstalledLayout.Find() != null);

    internal Task<PreparedUpdate> PrepareAsync(
        UpdateSource source,
        UpdateRelease release,
        UpdateArtifact artifact,
        Action<string> status,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // 锁定本次请求的来源和版本，增量不可用时也从同一来源下载完整包。
        UpdateFeed feed = Feed(source, release.Version);
        string directory = cacheFolder ?? UpdatePackageCache.Folder;
        return UpdatePreparation.PrepareAsync(release, artifact,
            (file, ct) => feed.DownloadAsync(file, directory, ct), InstalledLayout.Find, status, token);
    }

    private UpdateFeed Feed(UpdateSource source, Version? version = null)
    {
        string url = source switch
        {
            UpdateSource.GitHub when version == null => GitHub + "latest/download/",
            UpdateSource.GitHub => $"{GitHub}download/v{version}/",
            UpdateSource.Domestic => Oss,
            _ => throw new ArgumentOutOfRangeException(nameof(source))
        };
        return new UpdateFeed(_client, new Uri(url), verificationKey ?? PublicKey.Value);
    }

    public void Dispose() => _client.Dispose();
}
