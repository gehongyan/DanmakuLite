using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;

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

    public async Task<UpdateRelease?> CheckAsync(bool manual, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string key = PublicKey.Value;
        Version current = AppVersion.Current;
        UpdateFeed mirror = new(_github, new Uri(GitHub + "latest/download/"), key);
        UpdateRelease? release;
        try
        {
            release = await new UpdateFeed(_oss, new Uri(Oss), key).CheckAsync(current, ct);
        }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested)
        {
            return await mirror.CheckAsync(current, ct);
        }
        if (!manual)
        {
            return release;
        }
        // 手动检查时也覆盖 GitHub 已发布但 OSS 仍在同步的时间段。
        try
        {
            return await mirror.CheckAsync(release?.Version ?? current, ct) ?? release;
        }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested)
        {
            return release;
        }
    }

    public async Task<string> DownloadAsync(UpdateRelease update, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string key = PublicKey.Value;
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DanmakuLite", "Updates");
        try
        {
            return await new UpdateFeed(_oss, new Uri(Oss), key).DownloadAsync(update, folder, ct);
        }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested)
        {
            Uri root = new($"{GitHub}download/v{update.Version}/");
            return await new UpdateFeed(_github, root, key).DownloadAsync(update, folder, ct);
        }
    }

    public static void Launch(string path, UpdateRelease update)
    {
        // 保持只读句柄直到创建安装进程，阻止校验后被改写或替换。
        using FileStream file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (update.Version <= AppVersion.Current || file.Length != update.Size
            || Convert.ToHexStringLower(SHA256.HashData(file)) != update.Sha256)
        {
            throw new InvalidOperationException("安装包已变化，请重新下载。");
        }

        using Process process = Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(path),
            ArgumentList = { "/UPDATE" }
        }) ?? throw new InvalidOperationException("无法启动安装程序。");
    }

    public void Dispose()
    {
        _oss.Dispose();
        _github.Dispose();
    }
}
