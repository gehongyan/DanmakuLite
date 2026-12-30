using System.IO;
using System.Net.Http;
using System.Reflection;

namespace DanmakuLite.Updates;

internal sealed class UpdateClient : IDisposable
{
    private const string Oss = "https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/";
    private const string GitHub = AppVersion.RepositoryUrl + "/releases/";
    private readonly HttpClient _oss = CreateClient(false);
    private readonly HttpClient _github = CreateClient(true);
    private static readonly Lazy<string> PublicKey = new(() => ReadPublicKey(typeof(UpdateClient).Assembly));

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

    private static HttpClient CreateClient(bool redirect) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = redirect,
        MaxAutomaticRedirections = 5,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(6),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });

    public async Task<UpdateRelease?> CheckAsync(bool manual, UpdateChannel? switchTo, CancellationToken ct)
    {
        UpdateChannel target = switchTo ?? UpdateChannel.Current;
        bool switching = manual && switchTo != null && target != UpdateChannel.Current;
        ct.ThrowIfCancellationRequested();
        string key = PublicKey.Value;
        Version current = AppVersion.Current;
        UpdateFeed mirror = new(_github, new Uri(GitHub + "latest/download/"), key);
        UpdateRelease? release;
        try
        {
            release = await new UpdateFeed(_oss, new Uri(Oss), key).CheckAsync(current, ct, target, switching);
        }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested)
        {
            return await mirror.CheckAsync(current, ct, target, switching);
        }
        if (!manual)
        {
            return release;
        }
        // 手动检查时也覆盖 GitHub 已发布但 OSS 仍在同步的时间段。
        try
        {
            UpdateRelease? other = await mirror.CheckAsync(release?.Version ?? current, ct, target,
                switching && release == null);
            return other ?? release;
        }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested)
        {
            return release;
        }
    }

    internal static UpdateArtifact Choose(UpdateRelease update) =>
        update.Select(AppVersion.Current, UpdateChannel.Current,
            update.Deltas.Count > 0 && InstalledLayout.Find() != null);

    internal Task<PreparedUpdate> PrepareAsync(
        UpdateRelease release,
        UpdateArtifact artifact,
        Action<string> status,
        CancellationToken token) =>
        UpdatePreparation.PrepareAsync(release, artifact,
            (file, ct) => DownloadAsync(release.Version, file, ct), InstalledLayout.Find, status, token);

    private async Task<string> DownloadAsync(Version version, UpdateArtifact update, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string key = PublicKey.Value;
        string folder = UpdatePackageCache.Folder;
        try
        {
            return await new UpdateFeed(_oss, new Uri(Oss), key).DownloadAsync(update, folder, ct);
        }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested)
        {
            Uri root = new($"{GitHub}download/v{version}/");
            return await new UpdateFeed(_github, root, key).DownloadAsync(update, folder, ct);
        }
    }

    public void Dispose()
    {
        _oss.Dispose();
        _github.Dispose();
    }
}
